namespace FaceUnlock;

public enum WatchState { Watching, Passed, Paused }

/// <summary>
/// Watches the camera for as long as the PC is locked and unlocks by itself. Two rules keep that sensible:
/// locking the PC while you sit there leaves a moment to get up before it looks for you, and scans that see
/// the wrong face or a picture count, until too many of them pause it. No camera or Windows code in here.
/// </summary>
/// <param name="lockedAt">When the PC locked, if that was before the first frame.</param>
/// <param name="yawFront">Face.Yaw when the owner looks ahead, to notice them looking away.</param>
/// <param name="readyAt">From this time on it unlocks for someone who is simply looking at it, on the same clock
/// as the frames. Null after signing out, when it waits until someone looks away, comes back or uses the PC.</param>
public sealed class Watcher(Func<double, Scanner> newScan, int fails, int maxFails, Action<int> saveFails,
    double? lockedAt = null, double yawFront = 0, double? readyAt = null)
{
    /// <summary>The key presses that locked the PC don't count as someone coming back.</summary>
    public const double Settle = 3, Away = 1, Rest = 1.5, LooksAway = 0.25;
    /// <summary>One person who isn't you or can't be told from a photo, sitting there, counts once in this many seconds.</summary>
    public const double SameStranger = 30;
    const string TooMany = "Too many tries. Use your PIN or password";

    Scanner? _scan;
    double _start = -1, _lastLook, _lastSeen = -1, _restUntil = -1, _strangerCounted = double.MinValue;
    int _fails = fails;

    /// <summary>Why it may unlock now, or null while it still waits.</summary>
    public string? Armed { get; private set; }
    /// <summary>The scan that's running, for showing how it goes.</summary>
    public Scanner? Scan => _scan;
    /// <summary>It has just turned someone down.</summary>
    public bool Refused { get; private set; }
    /// <summary>The newest frame shows someone who isn't the owner and was just turned down. Once per visit.</summary>
    public bool Caught { get; private set; }
    /// <summary>When a face was last near enough, on the clock of the frames.</summary>
    public double LastNear => _lastSeen;
    public WatchState State { get; private set; } = fails >= maxFails ? WatchState.Paused : WatchState.Watching;
    public string Message { get; private set; } = fails >= maxFails ? TooMany : "Look at the camera";

    /// <param name="o">What the newest frame shows.</param>
    /// <param name="lastInput">When a key or the mouse was last used, on the same clock as the frame.</param>
    public WatchState Feed(Observation o, double lastInput)
    {
        Caught = false;
        if (State != WatchState.Watching) return State;
        if (o.Far) o = o with { Face = null }; // someone across the room isn't asking for this PC
        if (_start < 0) _start = _lastLook = o.Time;
        if (o.Face != null)
        {
            if (o.Time - _lastSeen > 1) _strangerCounted = double.MinValue; // someone new, for all we know
            _lastSeen = o.Time;
        }
        if (Armed == null)
        {
            if (o.Face is { } f && Math.Abs(f.Yaw - yawFront) < LooksAway) _lastLook = o.Time;
            Armed = readyAt is { } ready && o.Time >= ready ? "time enough to leave"
                : o.Time - _lastLook >= Away ? "nobody was looking"
                : lastInput - (lockedAt ?? _start) >= Settle ? "someone used the PC" : null;
            Message = readyAt != null ? "Locked" : "Look away and back to sign in";
            if (Armed == null) return State;
            Message = "Look at the camera";
        }
        if (o.Time < _restUntil) return State;
        Refused = false;

        _scan ??= newScan(o.Time);
        switch (_scan.Feed(o))
        {
            case ScanState.Running: Message = _scan.Message; break;
            case ScanState.Passed: Message = _scan.Message; return State = WatchState.Passed;
            case ScanState.NoFace: _scan = null; Message = "Look at the camera"; break;
            case ScanState.Rejected:
                bool same = _scan.Stranger || _scan.Doubt, again = same && o.Time - _strangerCounted < SameStranger;
                if (same && !again) _strangerCounted = o.Time;
                if (!again) saveFails(++_fails);
                Caught = _scan.Stranger && !again;
                Message = _scan.Message;
                _scan = null;
                _restUntil = o.Time + Rest;
                Refused = true;
                if (_fails >= maxFails) { Message = TooMany; return State = WatchState.Paused; }
                break;
        }
        return State;
    }

    /// <summary>The camera was switched off to rest. What came before doesn't belong to what comes next.</summary>
    public void CameraRested() => _scan = null;
}
