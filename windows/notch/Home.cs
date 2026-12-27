using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The home page: the time and the weather side by side, with what's coming below. Music has a page of its own.</summary>
public sealed partial class NotchView
{
    const float ClockH = 112, HalfW = (R - L - Gap) / 2;

    /// <summary>Where the letters of a line stand, for a line of this height.</summary>
    static float Base(float top, float lineHeight, float size) => top + lineHeight / 2 + size * 0.3635f;

    int HomeCards => (InCall ? 1 : 0) + (Soon != null ? 1 : 0);
    double CardsFrom => Song + StripH + Gap;
    double HomeHeight => HomeQuick ? HomeQuickHeight + NewerLine : (HomeCards > 0 ? CardsFrom + HomeCards * CardRoom + 10 : Song + StripH + 20) + NewerLine;

    void Home(SKCanvas g, double a)
    {
        ClockFace(g, a);
        double call = Seen("home call", InCall);
        float cards = (float)Ease("home cards", CardsFrom);
        if (InCall) CallCard(g, cards, a * call);
        if (Soon is { } m) MeetingCard(g, m, cards + (float)(CardRoom * call), a);
        QuickRow(g, a);
        NewerRow(g, a);
    }

    void ClockFace(SKCanvas g, double a)
    {
        var c = CultureInfo.CurrentCulture;
        double weather = Seen("home sky there", Settings.HomeWeather);
        var time = SKRect.Create(L, PageTop, Lerp(R - L, HalfW, weather), ClockH);
        Tile(g, time, 22, a, 0.09);
        // The time itself is drawn with the closed notch's, because it grows out of that.
        string day = Clock.ToString("dddd", c) + ", " + Clock.ToString("M", c);
        float size = Math.Clamp(13 * (time.Width - 32) / Text.Width(day, 13, SKFontStyleWeight.Normal, DateFont), 11, 13);
        Turn(g, "day", day, a, time, (words, k) => Text.Draw(g, words, L + 16, Base(PageTop + 78, 16, 13), size, White, k * 0.69, room: time.Width - 30, family: DateFont));
        if (weather > 0.01) HomeWeather(g, SKRect.Create(R - HalfW, PageTop, HalfW, ClockH), a * weather);
        Glancing(g, a);
    }

    /// <summary>The colours of the sky: blue by day with a warm corner, deep at night, grey in the rain.</summary>
    static SKColor[] SkyOf(string icon, bool day, bool page) => icon switch
    {
        // The large one is deeper, as there is much more of it.
        "rain" or "storm" when page => [new(62, 92, 134), new(52, 71, 107), new(43, 51, 80)],
        "cloud" or "fog" when page && day => [new(58, 98, 168), new(66, 72, 138), new(74, 66, 118)],
        not "snow" when page => day ? [new(47, 107, 216), new(74, 63, 168), new(106, 62, 134)] : [new(27, 35, 80), new(42, 38, 92), new(58, 42, 102)],
        "rain" or "storm" => [new(70, 104, 156), new(74, 86, 134), new(92, 100, 128)],
        "snow" => [new(120, 160, 214), new(134, 150, 206), new(196, 206, 226)],
        "cloud" or "fog" => day ? [new(84, 124, 186), new(104, 118, 168), new(148, 140, 152)] : [new(44, 58, 100), new(58, 60, 102), new(82, 76, 108)],
        _ => day ? [new(47, 118, 240), new(96, 92, 222), new(255, 170, 110)] : [new(38, 52, 132), new(62, 48, 128), new(120, 78, 150)]
    };
    bool DayNow => Settings.Spot is { } at && Sun.Next(at.Lat, at.Lon, Clock.ToUniversalTime(), t => t is SunTurn.Sunrise or SunTurn.Sunset) is { } next ? next.Turn == SunTurn.Sunset : Clock.Hour is > 6 and < 20;

    /// <summary>A tile in the colours of the sky.</summary>
    void SkyTile(SKCanvas g, SKRect at, float round, double a, bool page = false)
    {
        Tile(g, at, round, a, 0.06);
        // On glass it stays glass: a colour of its own looks dirty over what is behind.
        if (Weather is not { } w || _skin.Surface is 2 or 3) return;
        Turn(g, "sky colours " + round, w.Icon + (DayNow ? "+" : "-"), a, SKRect.Inflate(at, 2, 2), (which, k) =>
        {
            var hues = SkyOf(which[..^1], which[^1] == '+', page);
            using var ink = new SKPaint { IsAntialias = true };
            if (page)
            {
                // Large, the warm light stands in the corner, and the colours run down below it.
                ink.Shader = Strand.Over(SKRect.Inflate(at, 2, 2), new(at.MidX - 40, at.Top - 10), new(at.MidX + 40, at.Bottom + 10), [hues[0].WithAlpha((byte)(255 * k)), hues[1].WithAlpha((byte)(255 * k)), hues[2].WithAlpha((byte)(255 * k))], [0, 0.55f, 1]);
                g.DrawRoundRect(at, round, round, ink);
                if (which is not ("sun+" or "weather+")) return;
                var warm = new SKColor(255, 178, 122);
                using var sun = new SKPaint { IsAntialias = true, Shader = SKShader.CreateRadialGradient(new(at.Left + at.Width * 0.9f, at.Top), at.Height * 1.2f, [warm.WithAlpha((byte)(115 * k)), warm.WithAlpha(0)], [0, 0.75f], SKShaderTileMode.Clamp) };
                g.DrawRoundRect(at, round, round, sun);
                return;
            }
            ink.Shader = Strand.Over(at, new(at.Left, at.Top), new(at.Left + at.Width * 0.72f, at.Bottom + at.Height * 0.25f), [hues[0].WithAlpha((byte)(190 * k)), hues[1].WithAlpha((byte)(150 * k)), hues[2].WithAlpha((byte)(112 * k))], [0, 0.58f, 1]);
            g.DrawRoundRect(at, round, round, ink);
        });
    }

    void HomeWeather(SKCanvas g, SKRect at, double a)
    {
        bool asked = Settings.Here || Settings.Town != "";
        Push(g, at, Do.Weather);
        SkyTile(g, at, 22, a);
        if (Hover(Do.Weather) is > 0.01 and var over) using (var light = Ink(White, a * 0.05 * over)) g.DrawRoundRect(at, 22, 22, light);
        float x = at.Left + 16, room = at.Width - 32;
        if (Weather is { } w)
        {
            string more = Outside is { } o ? o.Icon is "rain" or "snow" ? o.Main + " " + char.ToLower(o.More[0], CultureInfo.CurrentCulture) + o.More[1..] : o.Main : w.Place;
            Roll(g, "home weather", $"{w.Degrees:0}°", x, Base(at.Top + 14, 38, 32), 32, White, a, Semi);
            Morph(g, "home sky icon", w.Icon, at.Right - 30, at.Top + 33, 28, White, a);
            Turn(g, "home sky", w.Words, a, at, (words, k) => Text.Draw(g, words, x, Base(at.Top + 64, 17, 13), 13, White, k, Semi, room));
            Word(g, "home sun", more, a, at, _ => x, Base(at.Top + 81, 15, 11.5f), 11.5f, White, 0.8, room: room);
        }
        else
        {
            Icon(g, "weather", x + 14, at.Top + 33, 28, White, a * 0.75);
            Text.Draw(g, asked ? "Not here yet" : "Weather", x, Base(at.Top + 64, 17, 13), 13, White, a, Semi, room);
            Text.Draw(g, asked ? "It comes with the internet" : "Set your town", x, Base(at.Top + 81, 15, 11.5f), 11.5f, White, a * 0.62, room: room);
        }
        g.Restore();
        Spot(at, Do.Weather);
    }

    // ---- three small tiles while nothing plays ----

    void Glancing(SKCanvas g, double a)
    {
        var all = Glimpses;
        float wide = (R - L - Gap * (all.Count - 1)) / Math.Max(1, all.Count);
        for (int n = 0; n < all.Count; n++)
        {
            int i = n;
            var card = all[i];
            float width = (float)Ease("glance wide", wide), left = (float)Ease("glance " + i, L + i * (wide + Gap));
            var at = SKRect.Create(left, Song, width, StripH);
            Arrive(g, Page.Home, i + 1, p =>
            {
                Push(g, at, Do.Glance, i);
                Tile(g, at, 20, a * p, 0.09 + 0.05 * Hover(Do.Glance, i));
                // Several files lie on each other, everything else is one sign that turns into the next.
                double fan = Seen("fan " + i, card.Icon == "shelf" && Files.Count > 1);
                if (fan > 0.01) Fan(g, Files, at.Left + 24, at.MidY, 19, Hover(Do.Glance, i), 5, a * p * fan);
                if (fan < 0.99) Morph(g, "sign " + i, card.Icon, at.Left + 24, at.MidY, 20, card.Bad ? Red : White, a * p * (1 - fan));
                float room = at.Width - 56;
                Word(g, "card " + i, card.Main, a * p, at, _ => at.Left + 44, Base(at.Top + 16, 17, 13), 13, White, 1, Semi, room);
                Word(g, "more " + i, card.More, a * p, at, _ => at.Left + 44, Base(at.Top + 33, 15, 11.5f), 11.5f, White, 0.62, room: room);
                g.Restore();
            });
            Spot(at, Do.Glance, i);
        }
    }

    // ---- what plays ----

    /// <summary>The colour beside the cover's own: a little further round the wheel, and darker.</summary>
    static SKColor Beyond_(SKColor c)
    {
        c.ToHsv(out float h, out float s, out float v);
        return SKColor.FromHsv((h + 315) % 360, Math.Min(100, s * 1.05f), v * 0.72f);
    }

    /// <summary>Where the song is, with the time that has passed and the time that is left.</summary>
    void SeekLine(SKCanvas g, Track t, SKRect bar, double a)
    {
        double at = t.Seconds(Clock.ToUniversalTime());
        Wave(g, bar, _part, a, Mix(CoverTint, White, 0.35));
        string left = "-" + Minutes(t.Length.TotalSeconds - at);
        float line = Base(bar.Bottom + 6, 15, 11.5f);
        Text.Draw(g, Minutes(at), L, line, 11.5f, White, a * 0.62);
        Text.Draw(g, left, R - Text.Width(left, 11.5f, SKFontStyleWeight.Normal), line, 11.5f, White, a * 0.62);
        if (t.CanSeek) Spot(new SKRect(bar.Left - 4, bar.MidY - 10, bar.Right + 4, bar.MidY + 10), Do.Seek);
    }

    void LyricsButton(SKCanvas g, SKRect box, double a)
    {
        double hover = Hover(Do.Lyrics);
        Push(g, box, Do.Lyrics);
        using (var back = Ink(White, a * Math.Max(0.16 * _sings, 0.12 * hover))) g.DrawCircle(box.MidX, box.MidY, 16, back);
        Icon(g, "words", box.MidX, box.MidY, 19, White, a * Lerp(0.66 + 0.34 * hover, 1, _sings));
        g.Restore();
        Spot(box, Do.Lyrics);
    }

    const float WaveLong = 24, WaveHigh = 3;
    const double WaveTakes = 1.6;
    /// <summary>It moves on while the song does.</summary>
    bool Waving => !Calm && Open && (Page == Page.Music && Lengthy) && RestMusic;

    /// <summary>What has been played is a wave that runs along with the song. It lies down in a pause, and while it's held.</summary>
    void Wave(SKCanvas g, SKRect bar, double part, double a, SKColor tint)
    {
        double grow = Hover(Do.Seek), held = Press(Do.Seek), lively = Ease("wave", RestMusic ? 1 : 0, 9) * (1 - held);
        float y = bar.MidY, x = bar.Left + 2 + (bar.Width - 4) * (float)Math.Clamp(part, 0, 1), thick = 4 + 2 * (float)grow, knob = 5 + (float)(grow + held);
        if (x + knob + 3 < bar.Right) using (var rail = Ink(White, a * 0.18)) g.DrawRoundRect(new SKRect(x + knob + 3, y - thick / 2, bar.Right, y + thick / 2), thick / 2, thick / 2, rail);
        float high = WaveHigh * (float)lively, at = Calm ? 0 : (float)(_time / WaveTakes % 1), end = x - knob - 3;
        if (end > bar.Left + 2)
        {
            using var line = Line(tint, a, thick);
            line.StrokeCap = SKStrokeCap.Round;
            line.StrokeJoin = SKStrokeJoin.Round;
            using var path = new SKPath();
            path.MoveTo(bar.Left + 2, y);
            // It begins and ends in the middle of the line.
            for (float u = bar.Left + 3; u < end + 1.5f; u += 1.5f)
            {
                float v = Math.Min(u, end), soft = Math.Min(1, Math.Min(v - bar.Left - 2, end - v) / 12);
                path.LineTo(v, y - high * soft * MathF.Sin(((v - bar.Left) / WaveLong - at) * MathF.Tau));
            }
            g.DrawPath(path, line);
        }
        using var dot = Ink(White, a);
        g.DrawCircle(x, y, knob, dot);
    }

    /// <summary>Back, play and next, around the middle one.</summary>
    void Transport(SKCanvas g, Track t, float mid, float y, float apart, float size, double a)
    {
        for (int i = -1; i <= 1; i++)
        {
            bool can = i == 0 || (i < 0 ? t.CanPrevious : t.CanNext);
            var what = i < 0 ? Do.Previous : i > 0 ? Do.Next : Do.Play;
            double hover = can ? Hover(what) : 0;
            float x = mid + i * apart;
            if (can) Spot(SKRect.Create(x - apart / 2, y - 19, apart, 38), what);
            g.Save();
            g.Translate(x, y);
            g.Scale(size);
            using (var back = Ink(White, a * 0.14 * hover)) g.DrawCircle(0, 0, 19, back);
            float s = Calm ? 1 : Given(0.08 * hover, Press(what));
            g.Scale(i < 0 ? -s : s, s);
            double seen = a * (can ? 1 : 0.3);
            void Triangle(float from, float half, double k = 1)
            {
                using var ink = Ink(White, seen * k);
                using var round = Line(White, seen * k, 2.4);
                using var p = new SKPath();
                p.MoveTo(from, -half); p.LineTo(from + half * 1.6f, 0); p.LineTo(from, half); p.Close();
                g.DrawPath(p, ink);
                g.DrawPath(p, round);
            }
            if (i != 0)
            {
                Triangle(-7.6f, 7.2f);
                using var bar = Line(White, seen, 2.6);
                g.DrawLine(9, -8, 9, 8, bar);
            }
            else PlayOrPause(g, Plays("home", RestMusic), White, seen);
            g.Restore();
        }
    }
}
