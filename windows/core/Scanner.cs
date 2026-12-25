namespace FaceUnlock;

public enum ScanState { Running, Passed, Rejected, NoFace }

/// <summary>What one camera frame showed. Embed and Live are only called when they're needed.
/// Live says how real the face looks: see FaceEngine.Live. Close: see Scanner.TooClose.</summary>
public sealed record Observation(double Time, Face? Face, Func<float[]> Embed, bool Dark = false, bool Small = false, Func<double>? Live = null, bool Far = false, bool Close = false);

/// <summary>
/// Decides whether a run of frames is the enrolled person, live. It only ever has to look: a few frames in a
/// row that match from any learned angle and look like a real face, not a photo or a screen. The less clear
/// that is, the longer it looks. It never asks for anything, such as turning the head.
/// No camera or Windows code in here, so all of it can be tested.
/// </summary>
/// <param name="faces">Everyone who may unlock. One look has to be the same person all the way through.</param>
public sealed class Scanner(IReadOnlyList<Templates> faces, double start)
{
    public Scanner(Templates face, double start) : this([face], start) { }

    // OpenCV suggests 0.363 for "same person" with this model. Unlocking uses a stricter value.
    public const double MatchThreshold = 0.50;
    /// <summary>How real a face has to look, on average over the last so many frames (see FaceEngine.Live). A clear
    /// picture passes after three frames, a poor one takes up to a second or two. The owner of this app wants it
    /// fast, so a real face gets through at once in almost any light, and this stops about three in four of the
    /// photos and screens it was tried with, not more. See tests/core.</summary>
    public static readonly (int Frames, double Real)[] LooksRealAfter = [(3, 3.5), (6, 2), (24, 1)];
    /// <summary>A photo or screen often gives itself away for a moment while it's moved into place, and looks fine
    /// a second later. After three frames below Fake on average, a face has to look clearly real for a while. Real
    /// faces hardly ever get that low, so this doesn't slow them down.</summary>
    public const double Fake = -4.5, FakeFor = 5;
    static readonly (int Frames, double Real) AfterFake = (12, 4.2);
    /// <summary>The picture has to be at least so many times as wide and as high as the face. Closer than that, the edge
    /// of a print or a phone is outside the picture, and most of the ones that got through were held like that. A face
    /// that close counts only once it's a little further back. With a usual webcam that's nearer than about 40 cm.</summary>
    public const double TooClose = 1.65;
    /// <summary>So many of the newest pictures are also judged together. Noise, blur and a passing look differ from
    /// picture to picture and the person doesn't, so together they show who it is far better, at no extra time.</summary>
    const int Together = 8;
    public const double TimeLimit = 15, MismatchLimit = 3;
    const double HintAfter = 2.5;

    readonly Queue<double> _live = new();
    int _missed, _clear; // _clear: how many of the newest frames weren't too close
    bool _sawFace, _judged;
    double _lastSeen, _mismatchSince = -1, _matchedSince = -1, _fakeAt = double.MinValue;
    Face? _last;
    Templates _who = faces[0];
    readonly List<float[]> _look = [];

    public ScanState State { get; private set; } = ScanState.Running;
    public string Message { get; private set; } = "Look at the camera";
    /// <summary>True when it failed because the face was someone else's.</summary>
    public bool Stranger { get; private set; }
    /// <summary>True when it failed because the right face never looked real enough.</summary>
    public bool Doubt { get; private set; }
    public double LastScore { get; private set; }
    public double LastLive { get; private set; }
    /// <summary>Whose face it is, once it matches.</summary>
    public Templates? Who => _matchedSince >= 0 ? _who : null;
    /// <summary>Every picture of the face since it came into view, for Templates.Learn.</summary>
    public IReadOnlyList<float[]> Look => _look;

    public ScanState Feed(Observation o)
    {
        if (State != ScanState.Running) return State;
        if (o.Time - start > TimeLimit)
        {
            // Only ever too close: nothing was judged, so it isn't a failed try either.
            if (_matchedSince >= 0 && !_judged) return End(ScanState.NoFace, "Move back a little");
            Doubt = _matchedSince >= 0;
            return End(_sawFace ? ScanState.Rejected : ScanState.NoFace, Doubt ? "Couldn't see you clearly" : _sawFace ? "Face not recognised" : "No face seen");
        }
        if (o.Face is not { } face)
        {
            if (o.Time - _lastSeen > 0.5) { Restart(); _look.Clear(); }
            if (o.Time - _lastSeen > 1) { _mismatchSince = -1; Message = o.Dark ? "It's too dark to see you" : "Look at the camera"; }
            return State;
        }

        // A jump in place, size or angle means a different face or picture was swapped in.
        if (_last is { } prev && Jumped(prev, face, o.Time - _lastSeen)) { Restart(); _look.Clear(); }
        _last = face;
        _lastSeen = o.Time;
        _sawFace = true;

        var seen = o.Embed();
        _look.Add(seen);
        if (_look.Count > 90) _look.RemoveAt(0);
        var together = Templates.Mean(_look.TakeLast(Together));
        double Score(Templates f) => Math.Max(f.Score(seen), f.Score(together));
        var best = faces.MaxBy(Score)!;
        // Halfway through a look, only the person it started with counts.
        if (_matchedSince < 0) _who = best;
        LastScore = Score(_who);
        if (LastScore < MatchThreshold)
        {
            // One frame that doesn't match is normal. Several seconds of them is someone else.
            if (++_missed >= 3) Restart();
            if (_mismatchSince < 0) _mismatchSince = o.Time;
            if (o.Time - _mismatchSince >= MismatchLimit) { Stranger = true; return End(ScanState.Rejected, "Face not recognised"); }
            return State;
        }
        _missed = 0;
        _mismatchSince = -1;
        if (_matchedSince < 0) _matchedSince = o.Time;
        if (LooksReal(o)) return End(ScanState.Passed, "Recognised");
        Message = o.Close ? "Move back a little" : o.Time - _matchedSince < HintAfter ? "Look at the camera" : o.Small ? "Move a little closer" : "A bit more light would help";
        return State;
    }

    /// <summary>One frame proves little, so it takes the average of several in a row.</summary>
    bool LooksReal(Observation o)
    {
        if (o.Live == null) return false;
        _live.Enqueue(o.Live());
        _clear = o.Close ? 0 : _clear + 1;
        _judged |= !o.Close;
        if (_live.Count > LooksRealAfter[^1].Frames) _live.Dequeue();
        LastLive = _live.TakeLast(LooksRealAfter[0].Frames).Average();
        if (_live.Count >= LooksRealAfter[0].Frames && LastLive < Fake) _fakeAt = o.Time;
        // Restart leaves _fakeAt alone, so taking the picture away for a moment doesn't help.
        return o.Time - _fakeAt < FakeFor ? Real(AfterFake) : LooksRealAfter.Any(Real);

        bool Real((int Frames, double Real) r) => Math.Min(_live.Count, _clear) >= r.Frames && _live.TakeLast(r.Frames).Average() >= r.Real;
    }

    static bool Jumped(Face a, Face b, double dt)
    {
        double w = Math.Max(a.Box.Width, 1), slack = 1 + Math.Clamp(dt / 0.1, 0, 3);
        double move = a.Centre.DistanceTo(b.Centre) / w, grow = Math.Abs(Math.Log(Math.Max(b.Box.Width, 1) / w));
        return move > 0.25 * slack || grow > 0.2 * slack || Math.Abs(a.Yaw - b.Yaw) > 0.16 * slack;
    }

    void Restart()
    {
        _live.Clear();
        _clear = _missed = 0;
        _matchedSince = -1;
        Message = "Look at the camera";
    }

    ScanState End(ScanState s, string message) { if (State == ScanState.Running) (State, Message) = (s, message); return State; }
}
