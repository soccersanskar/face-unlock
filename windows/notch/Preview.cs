using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>While its looks are being chosen, a small notch above the settings shows right away what changes. The sliders are here too.</summary>
public sealed partial class NotchView
{
    /// <summary>A real notch that is always closed, with the same settings.</summary>
    NotchView? _sample;
    double _peek;

    /// <summary>What is in view is about how it looks.</summary>
    bool Peeking => Open && (Page == Page.Settings && Settings.Groups[Group] is "Look" or "Fonts" or "Closed" || Page == Page.Welcome && WelcomeStep is 1 or 2);
    float Peek => Page == Page.Settings && Settings.Groups[Group] is "Look" or "Fonts" or "Closed" || Page == Page.Welcome && WelcomeStep is 1 or 2 ? PeekRoom : 0;

    /// <summary>These only show while something plays, so pointing at one lets the small notch pretend.</summary>
    static readonly int[] OfMusic = [.. new[] { "Cleaner while something plays", "Time while music plays", "Title of what is playing", "Line that follows the song", "Sound bars follow the real sound" }.Select(Settings.Find)];

    void StepPeek(double dt)
    {
        // It's there at once when the page opens, and slides in from one group to the next.
        double to = Page == Page.Settings ? Peek > 0 ? 1 : 0 : _peek;
        _peek = _open < 0.02 || _page[(int)Page.Settings] < 0.02 ? to : Fade(_peek, to, dt, 14);
        if (!Peeking) return;
        var s = _sample ??= new NotchView { _w = new(200), _h = new(RestHeight), _r = new(13), _rest = 1 };
        (s.Settings, s.Clock, s.Power, s.Calm, s.Gadgets, s.Limits, s.Meetings) = (Settings, Clock, Power, Calm, Gadgets, _limits, Meetings);
        s.Weather = Weather;
        bool pretend = _hover.Any(h => h.Value > 0.5 && h.Key.What == Do.Setting && Page == Page.Settings && OfMusic.Contains(h.Key.Which / 10));
        _pretend = pretend && !RestMusic ? _pretend ?? new("Your song", "", null, true, TimeSpan.FromSeconds(70), TimeSpan.FromMinutes(3), Clock.ToUniversalTime(), false, false, false) : null;
        s.Track = RestMusic ? Track : _pretend;
        s.Pass(dt);
        s.Move(dt);
        if (s.Moving) _fading = true;
    }

    Track? _pretend;

    /// <summary>A piece of a desktop, with the closed notch at its top. For the fonts it's what the home page has.</summary>
    void DrawPeek(SKCanvas g, float top, double a)
    {
        if (a < 0.01 || _sample is not { } s) return;
        var tile = SKRect.Create(L, top, R - L, PeekRoom - 8);
        g.Save();
        using (var round = new SKRoundRect(tile, 13)) g.ClipRoundRect(round, SKClipOperation.Intersect, true);
        using (var sky = Ink(White, a))
        {
            // Light enough to tell the notch from it, and with something in it to see through to.
            sky.Shader = SKShader.CreateLinearGradient(new(tile.Left, tile.Top), new(tile.Right, tile.Bottom), [new(92, 108, 140), new(150, 160, 184), new(108, 100, 132)], SKShaderTileMode.Clamp);
            g.DrawRect(tile, sky);
        }
        using (var hill = Ink(White, a * 0.22)) { g.DrawCircle(tile.Left + 118, tile.Top + 34, 30, hill); g.DrawCircle(tile.Right - 96, tile.Top + 4, 24, hill); }
        bool layer = a < 0.995;
        if (layer) { using var fade = Ink(White, a); g.SaveLayer(fade); }
        if (Page == Page.Settings && Settings.Groups[Group] == "Fonts") Sample(g, tile);
        else
        {
            g.Translate(0, tile.Top);
            // As large as it would be, compared to how large it is now.
            float grown = _draft is { } d && d.Row == Settings.Find("Size") ? d.Value / (float)Math.Clamp(Settings.Size, 75, 150) : 1;
            grown = (float)Ease("sample grown", grown, 22);
            g.Scale(Math.Min(grown, (R - L - 12) / (float)(s._w.X + 2 * Flare)));
            s.Draw(g);
            Wear();
        }
        if (layer) g.Restore();
        g.Restore();
    }

    /// <summary>The time, the date and the weather in their fonts, a little smaller than on the home page.</summary>
    void Sample(SKCanvas g, SKRect tile)
    {
        g.Save();
        g.Translate(0, tile.Top);
        using (var shape = Shape(R - L - 40, tile.Height - 6, (float)(14 * Round), 8)) using (var back = Ink(Backing, Solid)) g.DrawPath(shape, back);
        float left = L + 36, right = R - 36, size = 34 * ClockSize / 54;
        var weight = ClockWeight(size);
        var c = CultureInfo.CurrentCulture;
        Text.Draw(g, HomeTime, left, 37 - (34 - size) * 0.36f, size, ClockColour, 1, weight, family: ClockFont);
        float x = left + (float)ClockWide(HomeTime, size) + 12;
        Text.Draw(g, Clock.ToString("dddd", c), x, 22.5f, 13.5f, White, 1, Semi, right - 78 - x, DateFont);
        Text.Draw(g, Clock.ToString("M", c), x, 38, 13.5f, White, 0.6, room: right - 78 - x, family: DateFont);
        var now = Weather ?? new(18, 1, true, "");
        var degrees = $"{now.Degrees:0}°";
        float wide = Text.Width(degrees, 14, Semi);
        Icon(g, now.Icon, right - wide - 14, 17.5f, 15, White, 1);
        Text.Draw(g, degrees, right - wide, 22.5f, 14, White, 1, Semi);
        float little = Math.Clamp(11 * 71 / Text.Width(now.Words, 11, SKFontStyleWeight.Normal), 9, 11);
        Text.Draw(g, now.Words, right - Math.Min(Text.Width(now.Words, little, SKFontStyleWeight.Normal), 72), 37.5f, little, White, 0.6, room: 73);
        g.Restore();
    }

    // ---- sliders ----

    const float SlideFrom = R - 182, SlideTill = R - 52;
    /// <summary>What a slider is at while it's held, for one that only takes effect once it's let go.</summary>
    (int Row, int Value)? _draft;
    static readonly SKColor[] Hues = [.. Enumerable.Range(0, 13).Select(i => Look.Rainbow(i * 30 % 360))];

    /// <summary>The colour of their own that a row is about.</summary>
    SKColor OwnOf(Settings.Row row) => row.Group == "Desktop" ? Settings.DeskOwnColour : Settings.OwnColour;

    static int HueOf(int colour)
    {
        new SKColor(0xFF000000 | (uint)colour).ToHsv(out float h, out _, out _);
        return (int)Math.Clamp(h, 0, 359);
    }

    /// <summary>Moves a slider to where the pointer is.</summary>
    public void SlideTo(int i, double x)
    {
        var row = Settings.Rows[i];
        if (row.Slide is not { } slide) return;
        double part = Math.Clamp((x - SlideFrom) / (SlideTill - SlideFrom), 0, 1), value = slide.From + part * (slide.To - slide.From);
        if (row.Rainbow)
        {
            var c = Look.Rainbow((float)value);
            row.Set(Settings, c.Red << 16 | c.Green << 8 | c.Blue);
            if (row.Group == "Desktop") Settings.DeskColour = Look.Own; else Settings.Accent = Look.Own;
        }
        else
        {
            int whole = Math.Clamp((int)Math.Round(value / 5) * 5, slide.From, slide.To);
            if (row.Label == "Size") _draft = (i, whole); else row.Set(Settings, whole);
        }
        _fading = true;
    }

    public void SlideEnd()
    {
        if (_draft is { } d) Settings.Rows[d.Row].Set(Settings, d.Value);
        _draft = null;
        _fading = true;
    }

    void Sliding(SKCanvas g, int i, Settings.Row row, (int From, int To) slide, float cy, double seen)
    {
        int now = _draft is { } d && d.Row == i ? d.Value : row.Rainbow ? HueOf(row.Get(Settings)) : row.Get(Settings);
        double part = Ramp(now, slide.From, slide.To), grow = Hover(Do.Slide, i) + 0.7 * Press(Do.Slide, i);
        double at = _switch[i] = Fade(_switch.GetValueOrDefault(i, part), part, _dt, 26);
        var bar = new SKRect(SlideFrom, cy - 2.5f, SlideTill, cy + 2.5f);
        float x = Lerp(bar.Left, bar.Right, at);
        if (row.Rainbow)
        {
            using (var all = Ink(White, seen)) { all.Shader = SKShader.CreateLinearGradient(new(bar.Left, 0), new(bar.Right, 0), Hues, SKShaderTileMode.Clamp); g.DrawRoundRect(SKRect.Inflate(bar, 0, 1), 3.5f, 3.5f, all); }
            int whose = row.Group == "Desktop" ? 1 : 0;
            double hover = Hover(Do.Pipette, whose);
            PushSmall(g, R - 15, cy, Do.Pipette, whose);
            using (var back = Ink(White, seen * (0.12 + 0.1 * hover))) g.DrawCircle(R - 15, cy, 13, back);
            Icon(g, "drop", R - 15, cy, 15, White, seen);
            g.Restore();
            Spot(SKRect.Create(R - 30, cy - 15, 30, 30), Do.Pipette, whose);
        }
        else
        {
            Slider(g, bar, at, seen);
            var text = now + "%";
            Text.Draw(g, text, R - 2 - Text.Width(text, 12.5f, Semi), cy + 4.4f, 12.5f, White, seen * 0.8, Semi);
        }
        using (var shade = Ink(SKColors.Black, seen * 0.35)) g.DrawCircle(x, cy + 0.8f, Lerp(8, 9, grow), shade);
        using (var knob = Ink(White, seen)) g.DrawCircle(x, cy, Lerp(7.5, 8.5, grow), knob);
        if (row.Rainbow) using (var dot = Ink(OwnOf(row), seen)) g.DrawCircle(x, cy, Lerp(5, 5.8, grow), dot);
        Spot(new SKRect(bar.Left - 10, cy - 14, bar.Right + 8, cy + 14), Do.Slide, i);
    }
}
