namespace FaceUnlock;

public enum EnrolStep { Settle, Turn, Done }

/// <summary>
/// Learns a face: first the person's own natural pose, wherever the camera sits, then a turn to
/// each side in either order. Every reason for waiting has a hint, and the waiting rules relax
/// with time, so it can't stay stuck without saying why.
/// </summary>
public sealed class Enroller
{
    public const int FrontNeeded = 6, SideNeeded = 4, HalfWanted = 4;
    const double SameFace = 0.35, FullTurn = Templates.TurnNeeded + 0.03;

    Templates _t = new();
    readonly List<(double Time, double Yaw)> _recent = [];
    readonly List<(float[] V, double Yaw, double Width)> _front = [];
    readonly List<double> _live = [];
    double _liveAt = -1;
    double _firstSeen = -1, _lastFace = -1, _lastSample = -1, _lastProgress = -1, _unlikeSince = -1, _shift, _reachLeft, _reachRight;

    public EnrolStep Step { get; private set; } = EnrolStep.Settle;
    public string Title { get; private set; } = "Look at the camera";
    public string Hint { get; private set; } = "";
    /// <summary>True when the hint is about something that's wrong, not just what to do next.</summary>
    public bool Problem { get; private set; }
    public Templates? Result { get; private set; }

    /// <summary>How much of the turn to each side is done, 0 to 1. Only goes down when it starts over.</summary>
    public double Left { get; private set; }
    public double Right { get; private set; }
    public double Centre => Step == EnrolStep.Settle ? (double)_front.Count / FrontNeeded : 1;
    /// <summary>Where the head points now: -1 is a full turn to the person's right, 1 to their left.</summary>
    public double Turn => Step == EnrolStep.Turn ? Math.Clamp(_shift / FullTurn, -1.6, 1.6) : 0;

    public void Feed(Observation o, CameraChoice camera)
    {
        if (Step == EnrolStep.Done) return;
        if (o.Face is not { } f)
        {
            if (o.Time - _lastFace > 0.4) { Hint = o.Dark ? "It's too dark to see you" : "Move your face into view"; Problem = true; _shift = 0; }
            return;
        }
        _lastFace = o.Time;
        Problem = false;
        if (_firstSeen < 0) _firstSeen = _lastProgress = o.Time;
        if (o.Live != null && o.Time - _liveAt >= 0.1) { _live.Add(o.Live()); _liveAt = o.Time; }
        if (Step == EnrolStep.Settle) Settle(o, f); else TurnTo(o, f, camera);
        if (Step == EnrolStep.Done) return;
        if (o.Dark) (Hint, Problem) = ("A bit more light would help", true);
        else if (o.Small) (Hint, Problem) = ("Move a little closer", true);
    }

    void Settle(Observation o, Face f)
    {
        _recent.Add((o.Time, f.Yaw));
        _recent.RemoveAll(r => o.Time - r.Time > 0.5);
        double waited = o.Time - _firstSeen;
        // Strict at first, then steadily more forgiving.
        double reach = waited < 6 ? 0.35 : 0.5, steady = waited < 3 ? 0.06 : waited < 6 ? 0.12 : 1;
        if (Math.Abs(f.Yaw) > reach) { Hint = "Turn to face the camera"; return; }
        if (_recent.Max(r => r.Yaw) - _recent.Min(r => r.Yaw) > steady) { Hint = "Hold still for a moment"; return; }
        Hint = "";
        if (o.Time - _lastSample < 0.1) return;
        _lastSample = o.Time;
        _front.Add((o.Embed(), f.Yaw, f.Width));
        if (_front.Count < FrontNeeded) return;

        // Judge the samples against each other, so that one bad early frame can't spoil the rest.
        var middle = _front.MaxBy(a => _front.Sum(b => Templates.Dot(a.V, b.V)));
        var good = _front.Where(a => Templates.Dot(a.V, middle.V) >= SameFace && Math.Abs(a.Yaw - middle.Yaw) < 0.12).ToList();
        if (good.Count < FrontNeeded - 1) { _front.Clear(); _front.AddRange(good); return; }
        _t.Front = [.. good.Select(g => g.V)];
        _t.YawFront = good.Average(g => g.Yaw);
        _t.WidthFront = good.Average(g => g.Width);
        Step = EnrolStep.Turn;
        _lastProgress = o.Time;
        Title = "Slowly turn your head";
    }

    void StartOver(double time)
    {
        _t = new();
        _front.Clear(); _recent.Clear(); _live.Clear();
        _reachLeft = _reachRight = Left = Right = _shift = 0;
        _unlikeSince = -1;
        _firstSeen = _lastProgress = time;
        (Step, Title, Hint) = (EnrolStep.Settle, "Look at the camera", "");
    }

    void TurnTo(Observation o, Face f, CameraChoice camera)
    {
        _shift = f.Yaw - _t.YawFront;
        bool left = _shift > 0;
        double size = Math.Abs(_shift);
        var side = left ? _t.Left : _t.Right;

        if (left) _reachLeft = Math.Max(_reachLeft, size); else _reachRight = Math.Max(_reachRight, size);
        if (size is >= Templates.TurnNeeded and < 0.7 && side.Count < SideNeeded && o.Time - _lastSample >= 0.06)
        {
            var v = o.Embed();
            if (_t.ScoreSetup(v) >= SameFace) { side.Add(v); _lastSample = _lastProgress = o.Time; }
        }
        else if (size is >= 0.07 and < Templates.TurnNeeded && o.Time - _lastSample >= 0.06)
        {
            // Taken on the way, never waited for.
            var half = left ? _t.LeftHalf : _t.RightHalf;
            if (half.Count < HalfWanted)
            {
                var v = o.Embed();
                if (_t.ScoreSetup(v) >= SameFace) { half.Add(v); _lastSample = o.Time; }
            }
        }
        else if (size < 0.07 && o.Time - _lastSample >= 0.1)
        {
            // Looking ahead again must show the face it began with. If it doesn't, that was a bad moment to begin:
            // the head was thrown back, or someone else walked by. It starts over by itself.
            _lastSample = o.Time;
            if (_t.ScoreSetup(o.Embed()) >= SameFace) _unlikeSince = -1;
            else if (_unlikeSince < 0) _unlikeSince = o.Time;
            else if (o.Time - _unlikeSince > 1) { StartOver(o.Time); return; }
        }
        // The turn fills most of a side; the samples taken there fill the rest.
        double Fill(double reach, int n) => 0.8 * Math.Clamp((reach - 0.03) / (Templates.TurnNeeded - 0.03), 0, 1) + 0.2 * n / SideNeeded;
        Left = Math.Max(Left, Fill(_reachLeft, _t.Left.Count));
        Right = Math.Max(Right, Fill(_reachRight, _t.Right.Count));

        bool leftDone = _t.Left.Count >= SideNeeded, rightDone = _t.Right.Count >= SideNeeded;
        if (leftDone && rightDone)
        {
            _t.Camera = camera;
            if (_live.Count >= 10)
            {
                _live.Sort();
                (_t.LiveUsual, _t.LiveLow) = (_live[_live.Count / 4], _live[_live.Count / 10]);
            }
            Step = EnrolStep.Done;
            Title = "Face captured";
            Hint = "";
            Result = _t;
            return;
        }
        if (leftDone || rightDone) Title = "Now the other way";
        Hint = size >= 0.7 ? "Not quite so far"
             : (left ? leftDone : rightDone) && size > 0.1 ? "Got that side"
             : o.Time - _lastProgress > 5 ? "Turn a little further" : "";
        Problem = size >= 0.7;
    }
}
