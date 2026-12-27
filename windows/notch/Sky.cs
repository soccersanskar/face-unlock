using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The weather's own page: now, the next hours and the next days.</summary>
public sealed partial class NotchView
{
    const float HourW = 56, SkyTall = 312, HoursTop = PageTop + 98, DaysTop = HoursTop + 92;
    const int DayRows = 7;
    int DaysShown => Math.Min(DayRows, Weather?.Days.Count ?? 0);
    double SkyHeight => Weather == null ? 196 : PageTop + SkyTall + 22;
    bool TownSet => Settings.Here || Settings.Town.Trim() != "";

    /// <summary>The weather on the home page leads to its own page, and that one, or a missing town, to where the town is set.</summary>
    public void GoWeather(bool town = false)
    {
        if (!town && TownSet && Has(Page.Weather)) { Go(Page.Weather); return; }
        GoGroup(Array.IndexOf(Settings.Groups, "Pages"));
        Go(Page.Settings);
    }

    void Sky(SKCanvas g, double a)
    {
        var c = CultureInfo.CurrentCulture;
        if (Weather is not { } w)
        {
            Icon(g, "weather", 0, 78, 34, White, a * 0.6);
            var words = TownTrouble != "" ? TownTrouble : TownSet ? "The weather isn't here yet" : "Where should the weather be from?";
            Turn(g, "sky none", words, a, new SKRect(L, 98, R, 126), (text, k) => Text.Draw(g, text, -Text.Width(text, 14, Semi) / 2, 116, 14, White, k, Semi));
            Pill(g, SKRect.Create(-62, 132, 124, 34), TownSet ? "Change town" : "Set your town", a, Do.Weather, 1, strong: !TownSet);
            return;
        }

        var box = SKRect.Create(L, PageTop, R - L, SkyTall);
        SkyTile(g, box, 24, a, true);
        a *= Come("sky", w.Place);
        float x = L + 18, right = R - 18;

        // Now, with the place above it. A click on that changes it.
        double over = Hover(Do.Weather, 1);
        var place = w.Place == "" ? "Change town" : w.Place;
        PushSmall(g, x + 40, PageTop + 24, Do.Weather, 1);
        float named = Text.Draw(g, place, x, Base(PageTop + 16, 17, 13), 13, White, a, Semi, 200);
        Icon(g, "note", x + named + 10, PageTop + 24, 12, White, a * (0.55 + 0.45 * over));
        g.Restore();
        Spot(new SKRect(x - 8, PageTop + 8, x + named + 20, PageTop + 38), Do.Weather, 1);
        Roll(g, "sky degrees", $"{w.Degrees:0}°", x - 2, Base(PageTop + 33, 56, 52), 52, White, a, Semi);
        Morph(g, "sky icon", w.Icon, right - 15, PageTop + 31, 30, White, a);
        const float most = 210;
        Turn(g, "sky words", w.Words, a, new SKRect(right - most, PageTop + 48, right + 4, PageTop + 70), (text, k) => Text.Draw(g, text, right - Math.Min(Text.Width(text, 13, Semi), most), Base(PageTop + 50, 17, 13), 13, White, k, Semi, most + 1));
        var today = w.Days.FirstOrDefault();
        var range = new List<string>();
        if (today != null) { range.Add($"H {today.High:0}°"); range.Add($"L {today.Low:0}°"); if (today.Wet >= 5) range.Add($"Rain {today.Wet}%"); }
        if (range.Count < 3 && w.Feels is { } f) range.Add($"Feels {f:0}°");
        Word(g, "sky range", string.Join("   ", range), a, new SKRect(right - most, PageTop + 68, right + 4, PageTop + 88), text => right - Math.Min(Text.Width(text, 11.5f, SKFontStyleWeight.Normal), most), Base(PageTop + 70, 15, 11.5f), 11.5f, White, 0.85, room: most + 1);

        // The next hours, which can be scrolled, and below them the next days: what's coming shows at once.
        var strip = new SKRect(L + 4, HoursTop - 4, R - 4, HoursTop + 78);
        using (var line = Ink(White, a * 0.14)) g.DrawRect(SKRect.Create(x, HoursTop - 8, right - x, 1), line);
        using (var line = Ink(White, a * 0.14)) g.DrawRect(SKRect.Create(x, DaysTop - 7, right - x, 1), line);
        g.Save();
        g.ClipRect(strip);
        // The last ones fade, as long as there are more to the right.
        float beyond = w.Hours.Count * Math.Max(HourW, (R - L - 36) / Math.Max(1, w.Hours.Count)) - (R - L - 36) - (float)_scroll[(int)Page.Weather];
        double fades = Ramp(beyond, 2, 26);
        if (fades > 0) g.SaveLayer(strip, null);
        TheHours(g, a);
        if (fades > 0)
        {
            using var edge = new SKPaint { BlendMode = SKBlendMode.DstIn, Shader = SKShader.CreateLinearGradient(new(strip.Right - 28, 0), new(strip.Right, 0), [SKColors.Black, SKColors.Black.WithAlpha((byte)(255 * (1 - fades)))], SKShaderTileMode.Clamp) };
            g.DrawRect(strip, edge);
            g.Restore();
        }
        g.Restore();
        TheDays(g, a);
        void TheHours(SKCanvas g, double a)
        {
            float scroll = (float)_scroll[(int)Page.Weather], pitch = Math.Max(HourW, (R - L - 36) / Math.Max(1, w.Hours.Count));
            for (int i = 0; i < w.Hours.Count; i++)
            {
                var hour = w.Hours[i];
                float mid = L + 18 + i * pitch + pitch / 2 - scroll;
                if (mid < L - HourW || mid > R + HourW) continue;
                int n = i;
                Arrive(g, Page.Weather, i, p =>
                {
                    double k = a * p;
                    Middle(n == 0 ? "Now" : HourText(hour.At, c), mid, HoursTop + 11, 11.5f, k * 0.85);
                    Icon(g, WeatherNow.IconOf(hour.Code, hour.Day), mid, HoursTop + 31, 19, White, k);
                    // The chance of rain goes where it matters.
                    if (hour.Wet >= 20) Middle(hour.Wet + "%", mid, HoursTop + 71, 10.5f, k * 0.8);
                    Middle($"{(n == 0 ? w.Degrees : hour.Degrees):0}°", mid, HoursTop + 56, 13, k, Semi);
                });
            }
        }
        void TheDays(SKCanvas g, double a)
        {
            float pitch = (R - L - 36) / Math.Max(1, DaysShown);
            for (int i = 0; i < DaysShown; i++)
            {
                var day = w.Days[i];
                float mid = L + 18 + i * pitch + pitch / 2;
                double k = a;
                Middle(i == 0 ? "Today" : c.TextInfo.ToTitleCase(day.Date.ToString("ddd", c)), mid, DaysTop + 11, 11.5f, k * 0.85);
                Icon(g, WeatherNow.IconOf(day.Code, true), mid, DaysTop + 31, 19, White, k);
                Middle($"{day.High:0}°", mid, DaysTop + 56, 13, k, Semi);
                Middle($"{day.Low:0}°", mid, DaysTop + 71, 11.5f, k * 0.72);
            }
        }
        // What else there is to know, in one line.
        var more = new List<string>();
        if (w.Wind != "") more.Add("Wind " + w.Wind);
        if (w.Damp is { } damp) more.Add($"Humidity {damp:0}%");
        if (w.Rises is { } up && w.Sets is { } down)
        {
            // Whichever comes next.
            var now = Clock.ToUniversalTime() + w.Offset;
            more.Add(now >= up && now < down ? "Sunset " + Times.Digits(down) : "Sunrise " + Times.Digits(up));
        }
        float low = Base(PageTop + SkyTall - 29, 15, 11.5f);
        Turn(g, "sky more", string.Join("    ", more), a, new SKRect(L, low - 14, R, low + 6), (text, k) => Text.Draw(g, text, x, low, 11.5f, White, k * 0.85, room: R - L - 36));

        void Middle(string text, float mid, float y, float size, double k, SKFontStyleWeight weight = SKFontStyleWeight.Normal) => Text.Draw(g, text, mid - Text.Width(text, size, weight) / 2, y, size, White, k, weight);
    }

    /// <summary>A whole hour, as short as it can be: 14:00, or 2 PM.</summary>
    static string HourText(DateTime at, CultureInfo c) => at.ToString(Times.Short.Contains('H') ? "H:mm" : "h tt", c);
}
