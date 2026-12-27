using SkiaSharp;

namespace FaceUnlock.Notch;

// The sign for face unlock, in the notch: the same lock as on the sign-in screen, which springs open into a check mark.
public sealed partial class NotchView
{
    /// <summary>When it starts to check, and when it knows you, in seconds.</summary>
    const double ChecksAt = 0.15, KnowsAt = 0.86;
    FaceUnlock.Sign? _lock;
    double _lockAt;

    void Recognised(SKCanvas g)
    {
        const float middle = 60;
        double t = _time - _faceAt + _faceSkips, a = Ramp(_face, 0.35, 1);
        bool known = _faceSkips > 0;
        // It follows from the time alone, so the notch on another screen shows the same.
        if (_lock == null || t < _lockAt) (_lock, _lockAt) = (new(), -1.2);
        _lock.Calm = Calm;
        while (_lockAt < t - 1e-6)
        {
            _lock.State = known || _lockAt >= KnowsAt ? SignState.Yes : _lockAt >= ChecksAt ? SignState.Checking : SignState.Looking;
            double step = Math.Min(1 / 60.0, t - _lockAt);
            _lock.Step(step);
            _lockAt += step;
        }
        // It comes out of the notch and goes back into it.
        float size = Calm ? 1 : Lerp(0.55, 1, a);
        double push = known && !Calm ? 1 + 0.04 * Math.Sin(Math.PI * Ramp(t, 1.05, 1.4)) : 1;
        g.Save();
        g.Scale(size, size, 0, 0);
        using (var all = Ink(White, a))
        {
            g.SaveLayer(all);
            _lock.Draw(new SkiaInk(g, clear: true), 0, middle, push, 1);
            g.Restore();
        }
        const string words = "Unlocked";
        Text.Draw(g, words, -Text.Width(words, 14, Semi) / 2, 124, 14, White, a * Ramp(t, 1.0, 1.3), Semi);
        g.Restore();
    }
}
