using SkiaSharp;

namespace FaceUnlock;

/// <summary>
/// The sign at the top of the sign-in screen: a small black notch at the edge of the screen that grows when it looks
/// for you, down into a small panel with a lock. When it's you the lock springs open into a check mark
/// and the panel goes back up, all in about a second. The unlock never waits for any of it.
/// Only the drawing; no Windows code in here. The lock itself is in Sign.cs.
/// </summary>
public sealed class Pill
{
    /// <summary>The size of the picture in points. The notch hangs from the middle of its top edge.</summary>
    public const int Width = 560, Height = 190;
    const int Narrow = 184, Low = 32, Open = 176, Tall = 142;
    /// <summary>How long after it knew you the panel goes back up, in seconds.</summary>
    const double Shuts = 0.8;
    /// <summary>And when the notch itself may go, if nothing else is coming.</summary>
    public const double Done = 1.15;

    static readonly SKTypeface Face = Find("Segoe UI Variable Display") ?? Find("Segoe UI") ?? SKTypeface.Default;

    static SKTypeface? Find(string name)
    {
        // A font that isn't there comes back as some other one.
        var f = SKTypeface.FromFamilyName(name, SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
        return f != null && f.FamilyName.StartsWith(name, StringComparison.OrdinalIgnoreCase) ? f : null;
    }

    readonly Spring _w = new(Narrow, 0.45, 0.78), _h = new(0, 0.45, 0.78), _corner = new(16, 0.45, 0.9), _ear = new(8, 0.45, 0.9), _shake = new(0, 0.227, 0.25), _up = new(0, 0.35, 0.9);
    readonly Spring _lock = new(0, 0.42, 0.85), _seen = new(0, 0.16, 1, true), _words = new(0, 0.16, 1, true), _show = new(0, 0.2, 1, true);
    readonly Sign _sign = new();
    /// <summary>Without motion one shape of the notch fades into the next: width, height, corners and ears.</summary>
    (double W, double H, double Corner, double Ear) _old = (Narrow, 0, 16, 8), _new = (Narrow, 0, 16, 8);
    readonly Spring _swap = new(1, 0.2, 1, true);
    string _state = "", _text = "";
    double _changedAt;
    bool _leaving;

    /// <summary>False once nothing moves, so the picture on the screen can stay as it is.</summary>
    public bool Busy { get; private set; } = true;
    public bool Gone => _leaving && _show.Value < 0.01;
    /// <summary>The panel is up again, and the notch is as small as while it rests.</summary>
    public bool Closed => _h.Value < Low + 4;

    public void Say(string line, double now)
    {
        var parts = line.Split('\t', 2);
        if (parts[0] == "no" && _state != "no") _shake.Kick(125);
        if (parts[0] != _state) _changedAt = now;
        _state = parts[0];
        if (parts.Length > 1) _text = parts[1];
        _words.Target = parts.Length > 1 ? 1 : 0;
    }

    public void Leave() => _leaving = true;

    public void Step(double now, double dt)
    {
        using var font = new SKFont(Face, 15);
        double since = now - _changedAt, words = _words.Target > 0.5 ? font.MeasureText(_text) + 48 : 0;
        bool open = !_leaving && _state is not ("" or "sleep" or "rest") && !(_state == "yes" && since > Shuts);
        (_w.Target, _h.Target) = open ? (Math.Max(Open, words), Tall) : (Narrow, _leaving ? 0 : Low);
        (_corner.Target, _ear.Target) = open ? (46, 14) : (16, 8);
        // Going back is a little quicker and without a bounce.
        (_w.Response, _h.Response) = open ? (0.45, 0.45) : (0.4, 0.4);
        // The lock comes when there's room for them.
        bool room = open && (_h.Value > 60 || Motion.Reduced);
        _lock.Target = _seen.Target = room ? 1 : 0;
        double up = open ? _words.Target : 0;
        if (!Motion.Reduced || _seen.Value < 0.02) _up.Target = up;
        _show.Target = _leaving && (_h.Value < 6 || Motion.Reduced) ? 0 : 1;
        if (Motion.Reduced)
        {
            // It's gone while it makes room for words, so nothing is seen to jump.
            if (_up.Target != up) _seen.Target = 0;
            var to = (_w.Target, _h.Target, _corner.Target, _ear.Target);
            if (!_leaving && to != _new) { (_old, _new) = (_new, to); _swap.Snap(0); _swap.Target = 1; }
        }
        if (open) _sign.State = _state switch { "yes" => SignState.Yes, "no" or "paused" => SignState.No, "scan" => SignState.Checking, _ => SignState.Looking };
        else if (_seen.Value < 0.01) _sign.State = SignState.Asleep; // so that it starts afresh next time
        bool moving = _sign.Step(dt) && (open || _seen.Value > 0.01);
        foreach (var s in new[] { _w, _h, _corner, _ear, _shake, _up, _lock, _seen, _words, _show, _swap }) { s.Step(dt); moving |= s.Moving; }
        Busy = moving || since < 1;
    }

    /// <summary>The notch: flat at the top, with small ears where it meets the edge of the screen, and soft corners below.</summary>
    static SKPath Notch(float x, float w, float h, float r, float e)
    {
        (r, e) = (Math.Min(r, h * 0.62f), Math.Min(e, h * 0.4f));
        float a = x - w / 2, b = x + w / 2;
        var p = new SKPath();
        p.MoveTo(a - e, -2); p.LineTo(a - e, 0);
        p.CubicTo(a - e * 0.45f, 0, a, e * 0.45f, a, e); p.LineTo(a, h - r);
        p.CubicTo(a, h - r * 0.36f, a + r * 0.36f, h, a + r, h); p.LineTo(b - r, h);
        p.CubicTo(b - r * 0.36f, h, b, h - r * 0.36f, b, h - r); p.LineTo(b, e);
        p.CubicTo(b, e * 0.45f, b + e * 0.45f, 0, b + e, 0); p.LineTo(b + e, -2);
        p.Close();
        return p;
    }

    public void Draw(SKCanvas g, double now)
    {
        g.Clear(SKColors.Transparent);
        float x = Width / 2f + (float)_shake.Value, show = (float)_show.Part;
        if (show < 0.01) return;
        if (!Motion.Reduced) { Draw(g, x, (_w.Value, _h.Value, _corner.Value, _ear.Value), show, true); return; }
        // The next one comes over the one before, and only then that one goes. So it never gets see-through on the way.
        double part = _swap.Part;
        bool grows = _new.H > _old.H;
        if (part < 0.995) Draw(g, x, _old, show * Math.Min(1, 2 - 2 * part), !grows);
        Draw(g, x, _new, show * Math.Min(1, 2 * part), grows || part >= 0.995);
    }

    /// <param name="inside">Also what is in it.</param>
    void Draw(SKCanvas g, float x, (double W, double H, double Corner, double Ear) shape, double show, bool inside)
    {
        float w = (float)shape.W, h = (float)shape.H;
        if (h < 1 || show < 0.01) return;
        using var notch = Notch(x, w, h, (float)shape.Corner, (float)shape.Ear);
        // All of it fades as one thing.
        using var whole = new SKPaint { Color = SKColors.Black.WithAlpha((byte)(255 * show)) };
        if (show < 0.999) g.SaveLayer(whole); else g.Save();
        using (var shadow = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, 110), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 9) })
        {
            g.Save(); g.Translate(0, 5); g.DrawPath(notch, shadow); g.Restore();
        }
        using (var body = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, 255) }) g.DrawPath(notch, body);

        if (inside) Within(g, notch, x, h);
        g.Restore();
    }

    void Within(SKCanvas g, SKPath notch, float x, float h)
    {
        g.Save();
        g.ClipPath(notch, antialias: true);
        // The lock keeps its place in the notch while that grows and shrinks, and makes room for words.
        double seen = _seen.Part, size = Motion.Reduced ? 1 : 0.35 + 0.65 * _lock.Value;
        _sign.Draw(new SkiaInk(g), x, Math.Min(1, h / Tall) * (70 - 10 * _up.Value), size, seen);
        double text = _words.Part * seen;
        if (text > 0.02)
        {
            using var font = new SKFont(Face, 15) { Edging = SKFontEdging.Antialias, Subpixel = true };
            using var ink = new SKPaint { IsAntialias = true, Color = SKColors.White.WithAlpha((byte)(255 * text)) };
            g.DrawText(_text, x, h * 0.82f + 5.4f, SKTextAlign.Center, font, ink);
        }
        g.Restore();
    }
}
