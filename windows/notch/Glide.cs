using SkiaSharp;

namespace FaceUnlock.Notch;

// Long titles glide by, as on a music player.
public sealed partial class NotchView
{
    const float GlideGap = 34, GlideSpeed = 27; // between its end and its next beginning, and per second
    const double GlideRest = 2.4, GlideEase = 0.8; // how long it can be read before it sets off, and how gently it starts and stops

    sealed class Glider(string text, float wide, double since) { public readonly string Text = text; public readonly float Wide = wide; public double Since = since, Seen = since; }
    readonly Dictionary<(string Which, string Text), Glider> _gliders = [];
    bool _glides;
    double _glideAt; // when the next one sets off

    /// <summary>Whether a title is gliding, or should be by now.</summary>
    bool Gliding => _glides || _glideAt > 0 && _time >= _glideAt;

    /// <summary>One line in the room there is. If it's longer, it rests for a moment, glides past once, and rests again.</summary>
    void Glide(SKCanvas g, string which, string text, float x, float baseline, float size, double alpha, float room, SKFontStyleWeight weight = SKFontStyleWeight.Normal, SKColor? tint = null)
    {
        if (Calm || alpha < 0.01) { Text.Draw(g, text, x, baseline, size, (tint ?? White), alpha, weight, room); return; }
        if (!_gliders.TryGetValue((which, text), out var m))
        {
            if (_gliders.Count > 12) _gliders.Clear();
            var plain = string.Concat(text.Where(c => !char.IsControl(c)));
            _gliders[(which, text)] = m = new(plain, Text.Width(plain, size, weight), _time);
        }
        if (m.Wide <= room) { Text.Draw(g, text, x, baseline, size, (tint ?? White), alpha, weight, room); return; }
        // Out of sight for longer than it ever rests: it starts over.
        if (_time - m.Seen > GlideRest + 1) m.Since = _time;
        m.Seen = _time;

        double way = m.Wide + GlideGap, takes = way / GlideSpeed + GlideEase, t = (_time - m.Since) % (GlideRest + takes) - GlideRest;
        double gone = Glided(t, way, takes);
        if (t >= 0) _glides = true;
        else if (_glideAt == 0 || _time - t < _glideAt) _glideAt = _time - t;

        // Arabic and Hebrew begin at the right, and so do they glide the other way.
        bool back = m.Text.FirstOrDefault(char.IsLetter) is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFEFC';
        float at = back ? x + room - m.Wide + (float)gone : x - (float)gone, next = back ? at - (float)way : at + (float)way;
        // It fades at the edges. Where it begins, only once it has moved.
        float soft = Math.Min(12, room / 5), start = (float)Math.Clamp(Math.Min(gone, way - gone) / 8, 0, 1);
        var area = new SKRect(x, baseline - size * 1.3f, x + room, baseline + size * 0.6f);
        g.Save();
        g.ClipRect(area);
        g.SaveLayer(area, null);
        foreach (var from in new[] { at, next }) if (from < area.Right && from + m.Wide > area.Left) Text.Draw(g, m.Text, from, baseline, size, (tint ?? White), alpha, weight, 1e6f);
        SKColor full = (tint ?? White).WithAlpha(255), begin = (tint ?? White).WithAlpha((byte)(255 * (1 - start))), end = (tint ?? White).WithAlpha(0);
        using (var edge = SKShader.CreateLinearGradient(new(area.Left, 0), new(area.Right, 0), back ? [end, full, full, begin] : [begin, full, full, end], [0, soft / room, 1 - soft / room, 1], SKShaderTileMode.Clamp))
        using (var mask = new SKPaint { Shader = edge, BlendMode = SKBlendMode.DstIn }) g.DrawRect(area, mask);
        g.Restore();
        g.Restore();
    }

    /// <summary>How far it has come: an even pace, with a gentle start and stop.</summary>
    internal static double Glided(double t, double way, double takes)
    {
        if (t <= 0) return 0;
        if (t >= takes) return way;
        if (t < GlideEase) return GlideSpeed * t * t / (2 * GlideEase);
        if (t > takes - GlideEase) return way - GlideSpeed * (takes - t) * (takes - t) / (2 * GlideEase);
        return GlideSpeed * (t - GlideEase / 2);
    }
}
