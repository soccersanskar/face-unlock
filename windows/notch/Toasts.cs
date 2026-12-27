using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// Several pop-ups at once lie on each other: the newest in front, and up to two that look out below it. Pointed at, they
/// spread out one under the other, and each can be opened, swiped away, or all of them cleared.
/// </summary>
public sealed partial class NotchView
{
    const int MostToasts = 8, ToastsSeen = 3, MostToastLines = 6;
    const float ClearRow = 42, PeekDown = 6;
    /// <summary>What stands for all of them, where a number says which one is meant.</summary>
    public const int ClearToasts = 99;

    /// <summary>Those behind the one in front, the newest first.</summary>
    Alert[] _stack = [];
    bool _gathers;

    /// <summary>All that wait to be read, the one in front first.</summary>
    public Alert[] Toasts => Alert == null ? [] : [_alert!, .. _stack];
    bool FannedOut => _stack.Length > 0 && Pointer != null && !_gathers && Alert != null;

    public void ShowAlert(Alert a, double seconds = 5)
    {
        // A reminder stays in front until it has been read. What comes meanwhile waits behind it.
        if (Kept)
        {
            _stack = [a, .. _stack.Where(o => o != a).Take(MostToasts - 2)];
            (_noteFor, _fading) = (Math.Max(_noteFor, _time - _noteAt + seconds), true);
            return;
        }
        Alert[] behind = [.. Toasts.Where(o => o != a && (o.Open == "" || o.Open != a.Open || o.Title != a.Title)).Take(MostToasts - 1)];
        double left = behind.Length > 0 ? _noteFor - (_time - _noteAt) : 0;
        Note(a.Title, false, Math.Max(seconds, left));
        (_alert, _stack, _alertHit, _gathers) = (a, behind, 0, false);
    }

    /// <summary>One of them goes, and the next one comes to the front.</summary>
    public void DropToast(int n)
    {
        if (n == ClearToasts)
        {
            // First they fold together.
            if (_stack.Length > 0 && !Calm) (_gathers, _noteFor) = (true, Math.Min(_noteFor, _time - _noteAt + 0.2)); else DropAlert();
            _fading = true;
            return;
        }
        if (_stack.Length == 0) { DropAlert(); return; }
        // Whoever has just swept one away still wants to read the others.
        (_noteFor, _alertHit, _fading) = (Math.Max(_noteFor, _time - _noteAt + 3), 0, true);
        if (n == 0) (_alert, _stack, _livelyAt) = (_stack[0], _stack[1..], -100);
        else if (n <= _stack.Length) _stack = [.. _stack.Where((_, i) => i != n - 1)];
    }

    /// <summary>Which of them is at this height.</summary>
    int ToastAt(double y)
    {
        if (!FannedOut) return 0;
        float below = 0;
        var all = Toasts;
        int seen = Math.Min(all.Length, ToastsSeen);
        for (int i = 0; i < seen; i++) if (y < (below += _toastRail.All.TryGetValue(all[i], out var p) ? (float)p.W.X : AlertH)) return i;
        return seen - 1;
    }
    int _toastOver;
    /// <summary>The one under the pointer, or the one in front.</summary>
    public Alert? Toast => Alert is not { } front ? null : FannedOut && _toastOver > 0 && _toastOver <= _stack.Length ? _stack[_toastOver - 1] : front;
    public int ToastNow => FannedOut ? _toastOver : 0;
    SKRect ClearSpot => SKRect.Create(ToastsWide / 2 - 14 - 84, (float)_h.X - 36, 84, 28);
    public bool OnClearAll => FannedOut && Pointer is { } p && ClearSpot.Contains((float)p.X, (float)p.Y);

    /// <summary>A longer message opens up while it's pointed at.</summary>
    float ToastTall(Alert a, bool open)
    {
        float tall = AlertTall(a);
        return !open || tall <= AlertH ? tall : tall + 17 * (Math.Min(MostToastLines, Text.Wrap(BodyOf(a), 13, WordsRoom(a), MostToastLines).Count) - 2);
    }
    bool OpensUp(int n) => Pointer != null && !_gathers && Alert != null && ToastNow == n;

    /// <summary>How large the notch is with them.</summary>
    float ToastsWide => FannedOut ? Math.Max(AlertWide(_alert!), _stack.Take(ToastsSeen - 1).Max(AlertWide)) : AlertWide(_alert!);
    float ToastsTall
    {
        get
        {
            float tall = ToastTall(_alert!, OpensUp(0));
            if (!FannedOut) return tall;
            for (int i = 1; i < Math.Min(ToastsSeen, _stack.Length + 1); i++) tall += ToastTall(_stack[i - 1], OpensUp(i));
            return tall + ClearRow;
        }
    }

    void StepToasts(double dt)
    {
        bool unseen = _note < 0.02 && !InNote;
        if (unseen || _alert == null) { if (_toastRail.All.Count > 0 || _gathers) { _toastRail.All.Clear(); _gathers = false; } if (_alert == null) _stack = []; return; }
        // Which one is pointed at is decided once a step, or it could change while one of them grows.
        _toastOver = Pointer is { } at ? ToastAt(at.Y) : 0;
        bool spread = FannedOut;
        float below = 0;
        var things = new List<(object, object, double, double, double)>();
        Alert[] all = [_alert, .. _stack.Take(ToastsSeen - 1)];
        for (int i = 0; i < all.Length; i++)
        {
            float tall = ToastTall(all[i], OpensUp(i));
            things.Add((all[i], all[i], 0, spread ? below : 0, tall));
            below += tall;
        }
        StepRail(_toastRail, things, _toastRail.All.Count == 0, dt, 0.03);
    }

    /// <summary>The ones behind, of which only the lower edge looks out. They are drawn before the notch.</summary>
    void DrawStack(SKCanvas g, SKPath front, float w, float h, float round)
    {
        bool on = Alert != null && !FannedOut;
        for (int i = 2; i >= 1; i--)
        {
            double out_ = Ease("toast peeks " + i, on && _stack.Length >= i ? 1 : 0, 18), seen = out_ * _note;
            if (seen < 0.01) continue;
            float wide = w * (1 - 0.05f * i), down = PeekDown * i * (float)out_;
            g.Save();
            g.Translate(0, down);
            using var shape = Body(wide, h, round);
            Paint(g, shape, wide, round, seen);
            // Lighter than the one in front, and a little in the colour of its app.
            var tone = _stack.Length >= i ? Mix(White, AlertColour(_stack[i - 1]), 0.45) : White;
            using (var light = Ink(tone, seen * (0.15 + 0.07 * i))) g.DrawPath(shape, light);
            g.ClipPath(shape, SKClipOperation.Intersect, true);
            g.Translate(0, -PeekDown * (float)out_);
            using var soft = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 2.5f);
            using var dark = Ink(SKColors.Black, seen * 0.6);
            dark.MaskFilter = soft;
            if (i == 1) g.DrawPath(front, dark); else using (var next = Body(w * 0.95f, h, round)) g.DrawPath(next, dark);
            g.Restore();
        }
    }
    double StackRoom => _stack.Length == 0 || _note < 0.01 ? 0 : PeekDown * 2 + 2;

    void DrawToasts(SKCanvas g, float w)
    {
        double spread = Seen("toasts spread", FannedOut, 14);
        float wide = (float)Ease("toasts wide", ToastsWide, 16);
        foreach (var p in _toastRail.Drawn.Reverse().ToArray())
        {
            var a = (Alert)p.Thing;
            int n = p.Gone ? -1 : p.Place;
            float y = (float)p.Y.X, tall = (float)p.W.X;
            // Behind the one in front it can't be read. It appears on its way down.
            double far = Math.Max(p.Goal.Y, 60), first = Seen("toast " + a.Title + a.Body, n == 0, 16), seen = _note * Math.Max(p.Gone ? 1 : first, Ramp(y, far * 0.35, far * 0.9)) * Math.Clamp(p.In, 0, 1);
            if (seen < 0.01) continue;
            var at = new SKRect(-wide / 2, y, wide / 2, y + tall);
            if (y > 1) using (var line = Ink(White, seen * spread * 0.1)) g.DrawRect(SKRect.Create(at.Left + 14 + TileW + 12, y, wide - 84, 0.8f), line);
            BehindIt(g, new SKRect(at.Left + 8, at.Top + 6, at.Right - 8, at.Bottom - 6), p, false, "x", new SKColor(150, 152, 162), 18, seen);
            g.Save();
            g.Translate((float)p.Pull.X, y);
            DrawAlert(g, a, wide, seen * (1 - 0.7 * Ramp(Math.Abs(p.Pull.X), wide * 0.5, wide)), n is 0 or -1, tall);
            g.Restore();
            if (Alert != null) Swipes(at, p, false, new(Do.Toast, n), wide);
        }
        if (spread < 0.01 || Alert == null) return;
        var clear = ClearSpot;
        float cy = (float)_h.X - ClearRow + 20;
        double k = _note * spread, over = Seen("toasts clear", OnClearAll, 18);
        if (_stack.Length >= ToastsSeen) Text.Draw(g, $"{_stack.Length + 1 - ToastsSeen} more", -wide / 2 + 16, cy + 4.3f, 12, White, k * 0.62);
        using (var back = Ink(White, k * (0.13 + 0.1 * over))) g.DrawRoundRect(SKRect.Create(clear.Left, cy - 14, clear.Width, 28), 14, 14, back);
        Text.Draw(g, "Clear all", clear.MidX - Text.Width("Clear all", 12.5f, Semi) / 2, cy + 4.4f, 12.5f, White, k, Semi);
    }
}
