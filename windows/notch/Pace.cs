namespace FaceUnlock.Notch;

/// <summary>
/// How much time each frame moves things along. The screen shows frames evenly, but the program wakes up a little early
/// or late each time. Moving by the measured time would make that visible as tiny jolts, so it's evened out.
/// </summary>
public sealed class Pace
{
    double _even, _behind;

    public void Restart() => (_even, _behind) = (0, 0);

    public double Step(double passed)
    {
        passed = Math.Clamp(passed, 0.001, 0.05);
        if (_even == 0) return _even = passed;
        double frames = Math.Max(1, Math.Round(passed / _even)), off = passed - frames * _even;
        // Another rhythm altogether, such as another screen.
        if (Math.Abs(off) > 0.45 * _even) { _behind = 0; return _even = passed; }
        _even += off / frames * 0.12;
        // What is evened out isn't lost, so an animation still takes as long as it should.
        _behind += passed - frames * _even;
        double back = _behind * 0.1;
        _behind -= back;
        return Math.Clamp(frames * _even + back, 0.001, 0.05);
    }
}
