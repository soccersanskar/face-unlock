using SkiaSharp;

namespace FaceUnlock;

/// <summary>
/// The small black face at the top of the sign-in screen: two eyes that look for you inside a thin ring, a light
/// that runs round the ring while your face is checked, and a white tick when it's you. The unlock never waits
/// for any of it. Only the drawing; no Windows code in here.
/// </summary>
public sealed class Pill
{
    /// <summary>The size of the picture in points. The pill is in the middle at the top.</summary>
    public const int Width = 560, Height = 130;
    const float Top = 18;
    const int Round = 76;

    static readonly SKTypeface Face = Find("Segoe UI Variable Display") ?? Find("Segoe UI") ?? SKTypeface.Default;

    static SKTypeface? Find(string name)
    {
        // A font that isn't there comes back as some other one.
        var f = SKTypeface.FromFamilyName(name, SKFontStyleWeight.SemiBold, SKFontStyleWidth.Normal, SKFontStyleSlant.Upright);
        return f != null && f.FamilyName.StartsWith(name, StringComparison.OrdinalIgnoreCase) ? f : null;
    }

    readonly Spring _drop = new(-90, 0.42, 0.8), _w = new(44, 0.42, 0.8), _h = new(36, 0.42, 0.8), _shake = new(0, 0.15, 0.2);
    readonly Spring _open = new(0, 0.3, 0.62), _smile = new(0, 0.4, 0.7), _look = new(0, 0.38, 0.9), _red = new(0, 0.3, 1, true);
    readonly Spring _ring = new(0, 0.35, 1, true), _arc = new(0, 0.22, 1, true), _gap = new(0, 0.4, 0.8), _full = new(0, 0.12, 1, true), _white = new(0, 0.34, 0.72), _words = new(0, 0.3, 1, true), _show = new(0, 0.3, 1, true);
    string _state = "", _text = "";
    double _changedAt, _shownAt = -1, _turn;
    bool _leaving;

    /// <summary>False once nothing moves, so the picture on the screen can stay as it is.</summary>
    public bool Busy { get; private set; } = true;
    public bool Gone => _leaving && _show.Value < 0.01;

    public void Say(string line, double now)
    {
        var parts = line.Split('\t', 2);
        if (parts[0] == "no" && _state != "no") _shake.Kick(330);
        if (parts[0] != _state) _changedAt = now;
        _state = parts[0];
        if (parts.Length > 1) _text = parts[1];
        _words.Target = parts.Length > 1 ? 1 : 0;
    }

    public void Leave() => _leaving = true;

    public void Step(double now, double dt)
    {
        using var font = new SKFont(Face, 15);
        double since = now - _changedAt, text = _words.Target > 0.5 ? font.MeasureText(_text) + 28 : 0;
        if (_shownAt < 0) _shownAt = now;
        var (w, h) = _state switch { "sleep" or "rest" => (84, 36), _ => (Round, Round) };
        (_w.Target, _h.Target) = (w + text, h);
        _open.Target = _state switch { "sleep" or "paused" => 0, "rest" => 0.45, _ => now - _shownAt < 0.08 ? 0 : 1 };
        _smile.Target = _state switch { "scan" => 0.6, "yes" => 1, "no" or "paused" => -0.7, _ => 0.15 };
        // Looks around for someone, then straight at them.
        _look.Target = _state == "look" ? Motion.Glance(since) : 0;
        _red.Target = _state is "no" or "paused" ? 1 : 0;
        _ring.Target = _state is "sleep" or "rest" or "" ? 0 : 1;
        _arc.Target = _state is "scan" or "yes" ? 1 : 0;
        _gap.Target = _state is "no" or "paused" ? 1 : 0;
        _full.Target = _state == "yes" ? 1 : 0;
        _white.Target = _state == "yes" && since >= Motion.Closed ? 1 : 0;
        // Straight ahead and running: the light starts where it last was, so it never jumps.
        if (_arc.Value > 0.01 && !Motion.Reduced) _turn += dt / Motion.Lap * (1 - 0.8 * _full.Part);
        _show.Target = _leaving ? 0 : 1;
        if (_leaving) _show.Response = 0.22;
        _drop.Target = 0;
        bool moving = false;
        foreach (var s in new[] { _drop, _w, _h, _shake, _open, _smile, _look, _red, _ring, _arc, _gap, _full, _white, _words, _show }) { s.Step(dt); moving |= s.Moving; }
        Busy = moving || !Motion.Reduced && _state is "scan" or "look" || since < 1 || _open.Value > 0.3 && Motion.Blink(now) > 0;
    }

    static SKColor Tone(double red, double alpha) => new(255, (byte)(255 - 186 * red), (byte)(255 - 197 * red), (byte)(255 * Math.Clamp(alpha, 0, 1)));

    public void Draw(SKCanvas g, double now)
    {
        g.Clear(SKColors.Transparent);
        float w = (float)Math.Max(20, _w.Value), h = (float)Math.Max(20, _h.Value), x = Width / 2f + (float)_shake.Value, y = Top + (float)_drop.Value;
        float white = (float)_white.Part, red = (float)_red.Part, show = (float)_show.Part;
        var pill = new SKRoundRect(new SKRect(x - w / 2, y, x + w / 2, y + h), h / 2);
        // It leaves by shrinking a little on its way up. When it's you, the white gives it a small bump.
        float zoom = _leaving && !Motion.Reduced ? 0.90f + 0.10f * show : 1 + 0.05f * (float)Math.Max(0, _white.Value - 1) * 4;
        g.Save();
        g.Translate(x, y + h / 2 - (Motion.Reduced ? 0 : 6 * (1 - show)));
        g.Scale(zoom);
        g.Translate(-x, -y - h / 2);
        using var layer = new SKPaint { Color = new SKColor(255, 255, 255, (byte)(255 * show)) };
        g.SaveLayer(layer);

        using (var shadow = new SKPaint { IsAntialias = true, Color = new SKColor(0, 0, 0, 130), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 9) })
        {
            g.Save(); g.Translate(0, 4); g.DrawRoundRect(pill, shadow); g.Restore();
        }
        if (white > 0.02)
        {
            using var glow = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, (byte)(110 * white)), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 14) };
            g.DrawRoundRect(pill, glow);
        }
        using (var body = new SKPaint { IsAntialias = true, Color = SKColors.Black }) g.DrawRoundRect(pill, body);

        g.Save();
        g.ClipRoundRect(pill, antialias: true);
        float text = (float)_words.Part, middle = y + h / 2;
        using var font = new SKFont(Face, 15) { Edging = SKFontEdging.Antialias, Subpixel = true };
        // The face stays on the left of any words.
        float fx = _words.Target > 0.5 || text > 0.02 ? x - w / 2 + Mix(w / 2, Round / 2f, text) : x;

        float round = h / 2 - 7 * h / Round;
        Ring(g, fx, middle, round, red, white, now);

        // Eyes and mouth.
        float size = Math.Min(h / 50f, Mix(1, 1.16f, (float)_ring.Part)), open = (float)Math.Clamp(_open.Value * (1 - 0.92 * (_open.Value > 0.3 ? Motion.Blink(now) : 0)), 0, 1.1);
        if (white < 0.98)
        {
            float seen = Math.Max(0, 1 - white * 2.5f), ex = fx + (float)_look.Value * 7 * size, ey = middle - 4 * size, bend = (float)_smile.Value * 6 * size;
            using var ink = new SKPaint { IsAntialias = true, IsStroke = true, StrokeCap = SKStrokeCap.Round };
            foreach (int s in new[] { -1, 1 })
            {
                float sx = ex + s * 11 * size, bright = Mix(0.55f, 0.95f, open);
                ink.Color = Tone(red, Math.Min(1, bright) * seen);
                ink.StrokeWidth = Mix(3.2f, 6, Math.Min(1, open * 2)) * size;
                if (open < 0.12) { using var lid = Curve(sx - 4.5f * size, ey, sx, ey + 4.5f * size, sx + 4.5f * size, ey); g.DrawPath(lid, ink); }
                else g.DrawLine(sx, ey - 5.5f * open * size, sx, ey + 5.5f * open * size, ink);
            }
            ink.Color = Tone(red, 0.8 * seen);
            ink.StrokeWidth = 3.4f * size;
            float mx = fx + (float)_look.Value * 5 * size, my = middle + 11 * size, mw = 6.5f * size;
            using var mouth = Curve(mx - mw, my - bend * 0.35f, mx, my + bend, mx + mw, my - bend * 0.35f);
            g.DrawPath(mouth, ink);
        }
        if (text > 0.02)
        {
            using var ink = new SKPaint { IsAntialias = true, Color = new SKColor(255, 255, 255, (byte)(235 * text * (1 - white))) };
            g.DrawText(_text, x - w / 2 + Round + 2 + (1 - text) * 8, middle + 5.4f, SKTextAlign.Left, font, ink);
        }

        // It's you: the closed ring fills inwards with white, and the tick is drawn into it.
        if (_white.Value > 0.01)
        {
            float full = round + 1.3f, thick = full * Math.Min(1, white);
            using var fill = new SKPaint { IsAntialias = true, Color = SKColors.White, IsStroke = thick < full - 0.5f, StrokeWidth = thick };
            g.DrawCircle(x, middle, fill.IsStroke ? full - thick / 2 : full, fill);
            double t = Motion.Reduced ? 1 : Motion.Between(now, _changedAt + Motion.TickFrom, _changedAt + Motion.TickTo);
            if (t > 0)
            {
                SKPoint a = new(x - 12, middle + 1), b = new(x - 4, middle + 9), d = new(x + 13, middle - 8.5f);
                float one = (float)Math.Min(t / 0.34, 1), two = (float)Math.Clamp((t - 0.34) / 0.66, 0, 1);
                using var line = new SKPath();
                line.MoveTo(a);
                line.LineTo(Mix(a.X, b.X, one), Mix(a.Y, b.Y, one));
                if (two > 0) line.LineTo(Mix(b.X, d.X, two), Mix(b.Y, d.Y, two));
                using var ink = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 4.6f, StrokeCap = SKStrokeCap.Round, StrokeJoin = SKStrokeJoin.Round, Color = SKColors.Black };
                g.DrawPath(line, ink);
            }
        }
        g.Restore();

        // A thin rim keeps the shape clear on a dark picture.
        using (var rim = new SKPaint { IsAntialias = true, IsStroke = true, StrokeWidth = 1, Color = Tone(red, 0.16 + 0.10 * red) })
            g.DrawRoundRect(pill, rim);
        g.Restore();
        g.Restore();
    }

    /// <summary>A thin ring that breathes, and the arc of light on it: a bright head with a tail that fades out.</summary>
    void Ring(SKCanvas g, float x, float y, float r, float red, float white, double now)
    {
        float ring = (float)_ring.Part, arc = (float)_arc.Part, full = (float)_full.Part, gap = (float)Math.Max(0, _gap.Value);
        if (ring < 0.01 || white > 0.99) return;
        var oval = new SKRect(x - r, y - r, x + r, y + r);
        double breath = Motion.Reduced ? 0.22 : 0.20 + 0.05 * Math.Sin(now * 1.9);
        using var ink = new SKPaint { IsAntialias = true, IsStroke = true, StrokeCap = SKStrokeCap.Round, StrokeWidth = 2 + 0.6f * red };
        // When it isn't you the ring opens at the top.
        ink.Color = Tone(red, ring * Math.Max(Math.Max(breath, 0.95 * red), Motion.Reduced ? 0.7 * arc : 0));
        g.DrawArc(oval, -90 + 34 * gap, 360 - 68 * gap, false, ink);
        if (arc < 0.01 || Motion.Reduced && full < 0.01) return;

        float head = (float)(_turn % 1) * 360 - 90, length = Mix(108, 360, full);
        ink.StrokeWidth = 2.6f;
        using (var glow = new SKPaint { IsAntialias = true, Color = Tone(red, 0.5 * arc * ring * (1 - full)), MaskFilter = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 5) })
            g.DrawCircle(x + r * MathF.Cos(head * MathF.PI / 180), y + r * MathF.Sin(head * MathF.PI / 180), 4, glow);
        // The gradient is turned with the arc, so its bright end is always the head.
        float tail = Mix(0, 1, full);
        using var shader = SKShader.CreateSweepGradient(new(x, y), [Tone(red, tail * arc * ring), Tone(red, arc * ring), Tone(red, arc * ring)], [0, length / 360 * 0.98f, 1],
            SKMatrix.CreateRotationDegrees(head - length, x, y));
        ink.Shader = shader;
        ink.StrokeCap = SKStrokeCap.Butt;
        ink.Color = SKColors.White;
        g.DrawArc(oval, head - length, length, false, ink);
        if (full > 0.9f) return;
        ink.Shader = null;
        ink.IsStroke = false;
        ink.Color = Tone(red, arc * ring);
        g.DrawCircle(x + r * MathF.Cos(head * MathF.PI / 180), y + r * MathF.Sin(head * MathF.PI / 180), 1.3f, ink);
    }

    static float Mix(float a, float b, float t) => a + (b - a) * t;

    static SKPath Curve(float ax, float ay, float cx, float cy, float bx, float by)
    {
        var p = new SKPath();
        p.MoveTo(ax, ay);
        p.QuadTo(cx, cy, bx, by);
        return p;
    }
}
