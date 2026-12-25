using SkiaSharp;

namespace FaceUnlock.Notch;

// Small helpers for what is drawn, so that whatever changes does so softly: a switch of colour, a row that comes, a row that moves up.
public sealed partial class NotchView
{
    sealed class Eased { public double X, At; public int Frame; }
    readonly Dictionary<string, Eased> _eased = [];
    readonly Dictionary<string, (int Frame, double Since, double At, bool Was)> _lists = [];
    int _frame;
    double _moved; // how long it has been moving altogether. Time in which nothing moved doesn't count.

    /// <summary>A number on its way to where it should be. One that wasn't drawn just before is there at once.</summary>
    double Ease(string key, double to, double speed = 13, double? from = null, double since = 0)
    {
        if (!_eased.TryGetValue(key, out var e))
        {
            if (_eased.Count > 400) foreach (var old in _eased.Where(p => p.Value.Frame < _frame - 1).Select(p => p.Key).ToArray()) _eased.Remove(old);
            _eased[key] = e = new() { Frame = -9 };
        }
        if (e.Frame < _frame - 1) (e.X, e.At) = (from ?? to, from == null ? _moved : _moved - since);
        if (e.X != to) e.X = Fade(e.X, to, Math.Max(0, _moved - e.At), speed);
        (e.At, e.Frame) = (_moved, _frame);
        return e.X;
    }

    /// <summary>From 0 to 1, for something that is there or not.</summary>
    double Seen(string key, bool on, double speed = 13) => Ease(key, on ? 1 : 0, speed);

    /// <summary>From 0 to 1, for something new in a list that is already in view. What comes along with its list is there at once.</summary>
    double Come(string list, string thing)
    {
        if (!_lists.TryGetValue(list, out var l) || l.Frame != _frame)
            _lists[list] = l = (_frame, _moved - l.At, _moved, l.Frame == _frame - 1);
        return Ease(list + " " + thing, 1, 12, l.Was ? 0 : null, l.Since);
    }

    static SKColor Mix(SKColor a, SKColor b, double k)
    {
        byte One(byte x, byte y) => (byte)Math.Round(x + (y - x) * Math.Clamp(k, 0, 1));
        return new(One(a.Red, b.Red), One(a.Green, b.Green), One(a.Blue, b.Blue), One(a.Alpha, b.Alpha));
    }

    /// <summary>A colour that runs over into the next one.</summary>
    struct Hue(SKColor c)
    {
        SKColor _from = c, _to = c;
        double _in = 1;
        public readonly SKColor Now => _in >= 1 ? _to : Mix(_from, _to, _in);
        public void Step(SKColor to, Func<double, double> fade) { if (to != _to) (_from, _to, _in) = (Now, to, 0); if (_in < 1) _in = fade(_in); }
    }

    // ---- what is chosen in the settings ----

    Hue _accent = new(SKColors.White), _backing = new(SKColors.Black);
    double _own, _clockTint, _through;
    SKColor Picked => Settings.Accent == Look.Own ? Settings.OwnColour : Look.Colour(Settings.Accent);
    SKColor Accent => _placed ? _accent.Now : Picked;
    SKColor Backing => _placed ? _backing.Now : Look.Back(Settings.Back);
    SKColor ClockColour => Mix(White, Accent, _clockTint);

    void StepLook(double dt)
    {
        double through = Math.Clamp(Settings.Through, 0, 60) / 100.0;
        if (!_placed)
        {
            (_accent, _backing) = (new(Picked), new(Look.Back(Settings.Back)));
            (_own, _clockTint, _through) = (Settings.Accent != 0 ? 1 : 0, Settings.ClockColour ? 1 : 0, through);
            return;
        }
        _accent.Step(Picked, x => Fade(x, 1, dt, 14));
        _backing.Step(Look.Back(Settings.Back), x => Fade(x, 1, dt, 10));
        _own = Fade(_own, Settings.Accent != 0 ? 1 : 0, dt, 12);
        _clockTint = Fade(_clockTint, Settings.ClockColour ? 1 : 0, dt, 12);
        _through = Fade(_through, through, dt, 14);
    }

    // ---- another font ----

    SKPicture? _before;
    double _melt;

    /// <summary>
    /// To be called right before many things change at once, such as the font or the whole profile. What is there now
    /// is kept, and melts into what comes.
    /// </summary>
    public void Melt()
    {
        if (Calm || !Visible) return;
        Wear();
        using var recorder = new SKPictureRecorder();
        float w = (float)_w.X, h = (float)_h.X;
        using var shape = Body(w, h, (float)Math.Max(_r.X, 0));
        Within(recorder.BeginRecording(new SKRect(-w / 2 - 20, -10, w / 2 + 20, h + 20)), shape, w);
        _before?.Dispose();
        _before = recorder.EndRecording();
        _melt = 1;
        _fading = true;
    }

    void StepMelt(double dt)
    {
        if (_before == null) return;
        _melt = Fade(_melt, 0, dt, 15);
        if (_melt > 0) return;
        _before.Dispose();
        _before = null;
    }

    // ---- the three places of the closed notch ----

    readonly Slot[] _slots = new Slot[3];
    readonly double[] _slotIn = [1, 1, 1];

    /// <summary>What was in a place leaves before something else takes it.</summary>
    void StepSlots(double dt)
    {
        Slot[] wanted = [Placed(Settings.Left), Placed(Settings.Middle), Placed(Settings.Right)];
        for (int i = 0; i < 3; i++)
        {
            if (_slots[i] == wanted[i]) { _slotIn[i] = Fade(_slotIn[i], 1, dt, 12); continue; }
            _slotIn[i] = _placed && !Calm && _rest * (1 - _open) > 0.02 ? Fade(_slotIn[i], 0, dt, 20) : 0;
            if (_slotIn[i] > 0.05) continue;
            Keep();
            _slots[i] = wanted[i];
            if (!_placed || Calm || _rest * (1 - _open) <= 0.02) _slotIn[i] = 1; else _fading = true;
        }
    }

    /// <summary>A number of which only some digits change, such as the time. Those roll upwards, and the others stay as they are.</summary>
    void Roll(SKCanvas g, string which, string text, float x, float baseline, float size, SKColor colour, double alpha, SKFontStyleWeight weight, int family)
    {
        if (!_turns.TryGetValue(which, out var t)) _turns[which] = t = new(text);
        if (t.Now != text)
        {
            (t.Was, t.Now) = (t.Now, text);
            t.In = Calm || alpha < 0.3 || t.Was.Length != text.Length ? 1 : 0;
            _fading = true;
        }
        if (t.In >= 1) { Text.Draw(g, text, x, baseline, size, colour, alpha, weight, family: family); return; }
        double old = 1 - Ramp(t.In, 0, 0.55), fresh = Ramp(t.In, 0.3, 1);
        float way = size * 0.55f;
        for (int i = 0; i < text.Length; i++)
        {
            string now = text[i].ToString(), was = t.Was[i].ToString();
            float at = x + (i == 0 ? 0 : Text.Width(text[..i], size, weight, family));
            if (now == was) { Text.Draw(g, now, at, baseline, size, colour, alpha, weight, family: family); continue; }
            Text.Draw(g, was, at, baseline - way * (float)(1 - old), size, colour, alpha * old, weight, family: family);
            Text.Draw(g, now, at, baseline + way * (float)(1 - fresh), size, colour, alpha * fresh, weight, family: family);
        }
    }
}
