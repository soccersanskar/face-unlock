using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// How a pop-up looks and moves. It takes its light from the app it comes from: a wash over the card, a glow around it and a
/// line that runs along its edge. The picture pops up, and a drawn one does something of its own. All of it is over within a
/// second, so a pop-up that is just there costs nothing.
/// </summary>
public sealed partial class NotchView
{
    const float AlertW = 420, AlertH = 72, TallH = 88, TileW = 44, ButtonRoom = 66;
    const double LivelyFor = 1.1;
    static float AlertWide(Alert a) => a.Second != "" ? 464 + ButtonWide(a) - 58 : AlertW;
    static float ButtonsRoom(Alert a) => a.Button == "" ? 0 : ButtonRoom + ButtonWide(a) - 58 + (a.Second == "" ? 0 : 60 + SecondWide(a) - 58);
    static float ButtonWide(Alert a) => a.Button == "" ? 58 : Math.Max(58, MathF.Ceiling(Text.Width(a.Button, 13, Semi)) + 24);
    static float SecondWide(Alert a) => a.Second == "" ? 58 : Math.Max(58, MathF.Ceiling(Text.Width(a.Second, 13, Semi)) + 20);
    static float WordsRoom(Alert a) => AlertWide(a) - 14 - TileW - 12 - 16 - ButtonsRoom(a);
    bool Covered(Alert a) => a.Private && !Settings.AlertText;
    string BodyOf(Alert a) => (Covered(a) ? "New notification" : a.Body).Replace('\n', ' ').Trim();
    /// <summary>A longer message gets a second line.</summary>
    float AlertTall(Alert a) => Text.Width(BodyOf(a), 13, SKFontStyleWeight.Normal) > WordsRoom(a) ? TallH : AlertH;

    // ---- its colour ----

    static readonly SKColor Blue = new(90, 170, 255), Coral = new(217, 119, 87), Violet = new(120, 132, 255);
    static readonly System.Runtime.CompilerServices.ConditionalWeakTable<SKImage, object> Tints = [];

    /// <summary>The colour of one of our own pictures.</summary>
    static SKColor KindColour(string icon) => icon switch { "rain" or "calendar" or "down" => Blue, "sunrise" or "sunset" or "bell" => Orange, "spark" => Coral, "headphones" => Violet, _ => White };

    /// <summary>What an app's own picture is mostly coloured in, strong enough to light something up.</summary>
    static SKColor LogoColour(SKImage logo)
    {
        if (Tints.TryGetValue(logo, out var known)) return (SKColor)known;
        var c = TintOf(logo, 78);
        Tints.AddOrUpdate(logo, c);
        return c;
    }

    SKColor AlertColour(Alert a) => !Settings.AppColour ? White : a.Tone ?? (a.Picture is { } logo ? LogoColour(logo) : KindColour(a.Icon));
    SKColor NoteColour => _alert is { } a ? AlertColour(a) : _noteBad ? Red : Settings.AppColour ? KindColour(_noteIcon) : White;
    /// <summary>Whether what is shown lights up. The volume and other small things don't.</summary>
    bool Shines => _alert != null || !_noteVolume && _noteGadget == null && (_noteSign == Sign.None || _noteSign == Sign.Tick && _noteBad) && (_noteBad || _noteIcon != "");

    // ---- how it comes ----

    double _livelyAt = -100, _halo;
    SKColor _haloColour = White;
    /// <summary>How white it is: that would be too bright at full strength.</summary>
    double _haloPlain = 1;
    double Lively => Calm ? 99 : _time - _livelyAt;
    bool Livelies => !Calm && InNote && !Open && Lively is >= 0 and < LivelyFor;

    /// <summary>Past its size and back, like something that lands.</summary>
    static double Pop(double t) => t <= 0 ? 0 : t > 0.8 ? 1 : 1 - 0.6 * Math.Exp(-t * 8) * Math.Cos(t * 15);

    void StepHalo(double dt)
    {
        bool on = InNote && !Open && !InFace && !Hidden && Shines;
        if (on)
        {
            // One pop-up after another: the light changes its colour on the way.
            var c = NoteColour; double k = _halo < 0.05 || Calm ? 1 : 1 - Math.Exp(-dt * 12);
            byte To(byte a, byte b) => Math.Abs(a - b) < 3 ? b : (byte)Math.Round(a + (b - a) * k);
            (_haloColour, _haloPlain) = (new(To(_haloColour.Red, c.Red), To(_haloColour.Green, c.Green), To(_haloColour.Blue, c.Blue)), k == 1 ? c == White ? 1 : 0 : Fade(_haloPlain, c == White ? 1 : 0, dt, 12));
            _fading |= _haloColour != c;
        }
        _halo = Fade(_halo, on ? 1 : 0, dt, on ? 9 : 14);
        StepToasts(dt);
    }

    /// <summary>The light around the notch. Bright when it comes, and calm after that.</summary>
    void DrawHalo(SKCanvas g, SKPath shape)
    {
        if (_halo < 0.01) return;
        double strength = _halo * Lerp(0.85, 0.42, Smooth(Ramp(Lively, 0.25, 1))) * Lerp(1, 0.55, _haloPlain);
        using var soft = Line(_haloColour, strength, 7);
        using var blur = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, 8);
        soft.MaskFilter = blur;
        g.DrawPath(shape, soft);
    }

    /// <summary>The light in the notch: a wash that starts at the picture, and a line that runs from the middle of the lower edge to both sides.</summary>
    void DrawShine(SKCanvas g, SKPath shape, float w, float h)
    {
        if (_halo < 0.01) return;
        var at = _alert != null ? new SKPoint(-w / 2 + 14 + TileW / 2, Math.Min(h, AlertTall(_alert)) / 2) : new SKPoint(_noteIcon != "" ? w / 2 - 24 : 0, h / 2);
        double fresh = 1 - Smooth(Ramp(Lively, 0.2, 0.9));
        void Wash(float reach, double alpha)
        {
            var c = _haloColour.WithAlpha((byte)(255 * alpha * _halo * Lerp(1, 0.45, _haloPlain)));
            using var shade = SKShader.CreateRadialGradient(at, reach, [c, c.WithAlpha((byte)(c.Alpha * 0.4)), c.WithAlpha(0)], [0, 0.45f, 1], SKShaderTileMode.Clamp);
            using var ink = new SKPaint { Shader = shade, IsAntialias = true };
            g.DrawRect(new SKRect(at.X - reach, at.Y - reach, at.X + reach, at.Y + reach), ink);
        }
        Wash(w * 0.6f, 0.26 + 0.12 * fresh);
        if (_alert != null) Wash(52, 0.28 + 0.27 * fresh);
        float run = w / 2 * (float)(Calm ? 1 : 1 - Math.Pow(1 - Ramp(Lively, 0.1, 0.65), 3));
        if (run < 1) return;
        var edge = _haloColour.WithAlpha((byte)(255 * _halo * Lerp(0.5, 1, fresh) * Lerp(1, 0.6, _haloPlain)));
        using var along = Strand.Along(new(-run, 0), new(run, 0), [edge.WithAlpha(0), edge, edge, edge.WithAlpha(0)], [0, 0.3f, 0.7f, 1]);
        using var line = Line(White, 1, 3.4);
        line.Shader = along;
        g.Save();
        g.ClipRect(new SKRect(-w / 2 - 20, h - 22, w / 2 + 20, h + 4));
        g.DrawPath(shape, line);
        g.Restore();
    }

    /// <summary>One of our own pictures, doing what it stands for once.</summary>
    void Play(SKCanvas g, string name, float cx, float cy, float size, SKColor colour, double alpha)
    {
        double t = Lively - 0.12, fades = Math.Exp(-Math.Max(0, t) * 4.5);
        if (Calm || t > LivelyFor - 0.12) { Icon(g, name, cx, cy, size, colour, alpha); return; }
        t = Math.Max(0, t);
        float dx = 0, dy = 0, turn = 0, up = 0, grow = 1;
        double still = 1 - Ramp(t, 0.7, LivelyFor - 0.12);
        switch (name)
        {
            case "bell": (turn, up) = ((float)(20 * Math.Sin(t * 21) * fades * still), -size * 0.4f); break;
            case "calendar": dy = -size * 0.24f * (float)(Math.Abs(Math.Sin(t * 8)) * fades * still); break;
            case "down" or "sunset": dy = -size * 0.9f * (float)Math.Pow(1 - Ramp(t, 0, 0.42), 3); break;
            case "sunrise": dy = size * 0.8f * (float)Math.Pow(1 - Ramp(t, 0, 0.6), 3); break;
            case "rain": dy = size * 0.1f * (float)(Math.Sin(t * 18) * fades * still); break;
            case "spark": turn = -90 * (float)Math.Pow(1 - Ramp(t, 0, 0.7), 3); break;
            case "x": dx = size * 0.16f * (float)(Math.Sin(t * 30) * fades * still); break;
            case "record" or "copy" or "headphones" or "home": grow = 1 + 0.16f * (float)(Math.Sin(t * 14) * fades * still); break;
        }
        if (name == "tick")
        {
            using var whole = SKPath.ParseSvgPathData(Icons[name].Data)!;
            using var measure = new SKPathMeasure(whole);
            using var part = new SKPath();
            measure.GetSegment(0, measure.Length * (float)Smooth(Ramp(t, 0.08, 0.42)), part, true);
            using var ink = Line(colour, alpha, 1.9);
            g.Save(); g.Translate(cx, cy); g.Scale(size / 24); g.Translate(-12, -12); g.DrawPath(part, ink); g.Restore();
            return;
        }
        g.Save();
        g.Translate(cx + dx, cy + dy);
        g.RotateDegrees(turn, 0, up);
        g.Scale(grow);
        Icon(g, name, 0, 0, size, colour, alpha * (name is "down" or "sunset" or "sunrise" ? Ramp(t, 0, 0.2) : 1));
        g.Restore();
    }

    // ---- the card ----

    /// <param name="front">The one that has just come. Those behind it have done their part.</param>
    /// <param name="whole">How high it is now, with the rest of a long message.</param>
    void DrawAlert(SKCanvas g, Alert a, float w, double seen, bool front, float whole)
    {
        double t = front ? Lively : 99;
        var body = BodyOf(a);
        var title = Covered(a) && a.From != "" ? a.From : a.Title;
        var lit = AlertColour(a);
        float h = AlertTall(a), left = -w / 2 + 14, x = left + TileW + 12, room = WordsRoom(a);
        bool tall = h > AlertH;
        var tile = SKRect.Create(left, (h - TileW) / 2, TileW, TileW);
        // One ring that leaves the picture.
        double away = Ramp(t, 0.12, 0.8);
        if (away is > 0 and < 1)
        {
            float out_ = 12 * (float)(1 - Math.Pow(1 - away, 2));
            using var ring = Line(lit, seen * 0.6 * (1 - away), 1.6);
            g.DrawRoundRect(SKRect.Inflate(tile, out_, out_), 11 + out_, 11 + out_, ring);
        }
        g.Save();
        float size = (float)Lerp(0.45, 1, Pop(t - 0.04));
        g.RotateDegrees((float)(Calm || t > 0.9 ? 0 : -9 * Math.Exp(-Math.Max(0, t - 0.04) * 7) * Math.Cos(t * 13) * (1 - Ramp(t, 0.6, 0.9))), tile.MidX, tile.MidY);
        g.Scale(size, size, tile.MidX, tile.MidY);
        using (var round = new SKRoundRect(tile, 11))
        {
            if (a.Picture is { } pic)
            {
                g.ClipRoundRect(round, SKClipOperation.Intersect, true);
                using var paint = Ink(White, seen);
                g.DrawImage(pic, tile, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
            }
            else
            {
                using (var back = Ink(a.Tone ?? lit, seen * (a.Tone != null ? 1 : lit == White ? 0.13 : 0.24))) g.DrawRoundRect(round, back);
                g.ClipRoundRect(round, SKClipOperation.Intersect, true);
                var ink = a.Tone is { } tone ? Look.On(tone) : Mix(lit, White, 0.25);
                if (front) Play(g, a.Icon, tile.MidX, tile.MidY, 25, ink, seen); else Icon(g, a.Icon, tile.MidX, tile.MidY, 25, ink, seen);
            }
        }
        g.Restore();

        // The words follow one after the other.
        void Late(double from, Action<double> draw)
        {
            double k = 1 - Math.Pow(1 - Ramp(t, from, from + 0.34), 3);
            Soft(g, k, 0, 9, new SKRect(-w / 2, 0, w / 2, h + 10), () => draw(seen * k));
        }
        float top = body == "" ? h / 2 + 5.2f : tall ? 29 : 31.5f;
        float fw = 0;
        if (a.From != "" && a.From != title && body != "")
        {
            fw = Math.Min(Text.Width(a.From, 11, Semi), 96);
            Late(0.2, s => Text.Draw(g, a.From, w / 2 - 16 - fw - ButtonsRoom(a), top - 1, 11, lit == White ? White : Mix(lit, White, 0.2), s * (lit == White ? 0.5 : 0.95), Semi, 97));
            fw += 10;
        }
        Late(0.08, s => Text.Draw(g, title, x, top, 15, White, s, Semi, room - fw));
        if (body != "") Late(0.14, s =>
        {
            if (!tall) { Text.Draw(g, body, x, top + 20, 13, White, s * 0.7, room: room); return; }
            // Pointed at, it opens up, and the last line in sight goes on instead of ending in dots.
            double more = Ramp(whole, h, h + 14);
            var lines = Text.Wrap(body, 13, room, 2);
            for (int i = 0; i < lines.Count; i++) Text.Draw(g, lines[i], x, top + 19 + 17 * i, 13, White, s * 0.7 * (i == 1 ? 1 - more : 1), room: room);
            if (more <= 0) return;
            lines = Text.Wrap(body, 13, room, MostToastLines);
            for (int i = 1; i < lines.Count; i++) Text.Draw(g, lines[i], x, top + 19 + 17 * i, 13, White, s * 0.7 * more * Ramp(whole, h + 17 * (i - 2), h + 17 * (i - 1)), room: room);
        });
        if (a.Button == "") return;
        Late(0.22, s => AlertButtons(g, a, w, h, s));
    }

    void AlertButtons(SKCanvas g, Alert a, float w, float h, double seen)
    {
        var at = SKRect.Create(w / 2 - 14 - ButtonWide(a), h / 2 - 15, ButtonWide(a), 30);
        // Each of several has buttons of its own.
        bool mine = Toast == a && !OnClearAll;
        string me = _stack.Length == 0 ? "" : a.Title + a.Body;
        double over = Seen("alert over" + me, mine && Pointer != null && !OnSecond, 18), other = Seen("alert other" + me, mine && OnSecond, 18), hit = Spring("alert hit" + me, mine && _alertHit == 1 ? 1 : 0, _alertHit == 1 ? Down : Back).X, hit2 = Spring("alert hit 2" + me, mine && _alertHit == 2 ? 1 : 0, _alertHit == 2 ? Down : Back).X;
        void Squeeze(double hover, double held) { g.Save(); float s = Calm ? 1 : Given(0.03 * hover, held); g.Scale(s, s, at.MidX, at.MidY); }
        Squeeze(over, hit);
        using (var back = Ink(White, seen * (1 - 0.14 * over))) g.DrawRoundRect(at, 15, 15, back);
        Text.Draw(g, a.Button, at.MidX - Text.Width(a.Button, 13, Semi) / 2, at.MidY + 4.6f, 13, SKColors.Black, seen, Semi);
        g.Restore();
        if (a.Second == "") return;
        at = SKRect.Create(at.Left - 4 - SecondWide(a), h / 2 - 15, SecondWide(a), 30);
        Squeeze(other, hit2);
        using (var back = Ink(White, seen * (0.14 + 0.1 * other))) g.DrawRoundRect(at, 15, 15, back);
        Text.Draw(g, a.Second, at.MidX - Text.Width(a.Second, 13, Semi) / 2, at.MidY + 4.6f, 13, White, seen, Semi);
        g.Restore();
    }
}
