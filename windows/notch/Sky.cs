using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The weather's own page: now, the next hours and the next days.</summary>
public sealed partial class NotchView
{
    const float HourW = 48, DayH = 23, HoursTop = 114, DaysTop = 200;
    const int DayRows = 5;
    int DaysShown => Math.Min(DayRows, Weather?.Days.Count ?? 0);
    double SkyHeight => Weather is not { } w ? 190 : (w.Hours.Count == 0 ? HoursTop : DaysTop) + (DaysShown > 0 ? DaysShown * DayH + 18 : 0) + 34;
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

        // Now.
        Turn(g, "sky icon", w.Icon, a, new SKRect(L - 4, 48, L + 50, 104), (icon, k) => Icon(g, icon, L + 22, 76, 40, White, k));
        var degrees = $"{w.Degrees:0}°";
        float x = L + 54, wide = Text.Width(degrees, 42, Semi);
        Turn(g, "sky degrees", degrees, a, new SKRect(x - 4, 46, x + wide + 8, 104), (text, k) => Text.Draw(g, text, x, 91, 42, White, k, Semi));
        x += wide + 12;
        var today = w.Days.FirstOrDefault();
        string range = today == null ? "" : $"{today.High:0}° / {today.Low:0}°", feels = w.Feels is { } f ? $"Feels like {f:0}°" : "";
        float side = Math.Max(Text.Width(range, 14, Semi), Text.Width(feels, 12.5f, SKFontStyleWeight.Normal)), room = R - side - 14 - x;
        a *= Come("sky", w.Place);
        Turn(g, "sky range", range, a, new SKRect(R - side - 8, 56, R + 4, 80), (text, k) => Text.Draw(g, text, R - Text.Width(text, 14, Semi), 73, 14, White, k, Semi));
        Text.Draw(g, feels, R - Text.Width(feels, 12.5f, SKFontStyleWeight.Normal), 92, 12.5f, White, a * 0.6);
        Turn(g, "sky words", w.Words, a, new SKRect(x - 4, 54, x + room + 4, 82), (text, k) => Text.Draw(g, text, x, 73, 16, White, k, Semi, room));
        double over = Hover(Do.Weather, 1);
        var place = w.Place == "" ? "Change town" : w.Place;
        PushSmall(g, x + 40, 88, Do.Weather, 1);
        float named = Text.Draw(g, place, x, 92, 12.5f, White, a * (0.6 + 0.4 * over), room: room - 16);
        Icon(g, "note", x + named + 9, 88, 12, White, a * (0.45 + 0.55 * over));
        g.Restore();
        Spot(new SKRect(x - 6, 78, x + named + 18, 100), Do.Weather, 1);

        // The next hours, in one strip that can be scrolled.
        if (w.Hours.Count > 0)
        {
            var strip = SKRect.Create(L, HoursTop, R - L, 78);
            Tile(g, strip, 14, a, 0.08);
            g.Save();
            g.ClipRoundRect(new SKRoundRect(strip, 14), SKClipOperation.Intersect, true);
            float scroll = (float)_scroll[(int)Page.Weather];
            bool wet = w.Hours.Any(h => h.Wet >= 20);
            for (int i = 0; i < w.Hours.Count; i++)
            {
                var hour = w.Hours[i];
                float mid = L + 4 + i * HourW + HourW / 2 - scroll;
                if (mid < L - HourW || mid > R + HourW) continue;
                bool first = i == 0;
                Arrive(g, Page.Weather, i, p =>
                {
                    double k = a * p;
                    Middle(first ? "Now" : HourText(hour.At, c), mid, HoursTop + 18, 11, k * (first ? 1 : 0.55));
                    Icon(g, WeatherNow.IconOf(hour.Code, hour.Day), mid, HoursTop + 35, 18, White, k);
                    // The chance of rain goes where it matters.
                    if (hour.Wet >= 20) Middle(hour.Wet + "%", mid, HoursTop + 54.5f, 9.5f, k * 0.6);
                    Middle($"{(first ? w.Degrees : hour.Degrees):0}°", mid, HoursTop + (wet ? 69 : 63), 12.5f, k);
                });
            }
            g.Restore();
        }

        // The next days. Each bar runs from the coldest to the warmest of its day, on the scale of all of them.
        float top = w.Hours.Count == 0 ? HoursTop : DaysTop;
        if (DaysShown > 0)
        {
            var days = w.Days.Take(DayRows).ToList();
            double low = days.Min(d => d.Low), span = Math.Max(1, days.Max(d => d.High) - low);
            Tile(g, SKRect.Create(L, top, R - L, DaysShown * DayH + 10), 14, a, 0.08);
            for (int i = 0; i < days.Count; i++)
            {
                var day = days[i];
                int n = i;
                float y = top + 5 + i * DayH + DayH / 2;
                Arrive(g, Page.Weather, i + 2, p =>
                {
                    double k = a * p;
                    var name = n == 0 ? "Today" : c.TextInfo.ToTitleCase(day.Date.ToString("dddd", c));
                    Text.Draw(g, name, L + 14, y + 4.4f, 12.5f, White, k * (n == 0 ? 1 : 0.85), Semi, 92);
                    Icon(g, WeatherNow.IconOf(day.Code, true), L + 124, y, 17, White, k);
                    if (day.Wet >= 10) Text.Draw(g, day.Wet + "%", L + 139, y + 4, 11, White, k * 0.5);
                    var (from, to) = ($"{day.Low:0}°", $"{day.High:0}°");
                    Text.Draw(g, from, 10 - Text.Width(from, 12.5f, Semi), y + 4.4f, 12.5f, White, k * 0.55, Semi);
                    Text.Draw(g, to, R - 14 - Text.Width(to, 12.5f, Semi), y + 4.4f, 12.5f, White, k, Semi);
                    const float left = 20, long_ = 130;
                    using (var rail = Ink(White, k * 0.14)) g.DrawRoundRect(SKRect.Create(left, y - 2, long_, 4), 2, 2, rail);
                    float a0 = left + long_ * (float)((day.Low - low) / span), a1 = left + long_ * (float)((day.High - low) / span * p + (day.Low - low) / span * (1 - p));
                    using (var bar = Ink(Accent, k)) g.DrawRoundRect(SKRect.Create(Math.Min(a0, left + long_ - 5), y - 2, Math.Max(5, a1 - a0), 4), 2, 2, bar);
                });
            }
            top += DaysShown * DayH + 18;
        }

        // What else there is to know, in one line.
        var more = new List<string>();
        if (w.Wind != "") more.Add("Wind " + w.Wind);
        if (w.Damp is { } damp) more.Add($"Humidity {damp:0}%");
        if (w.Rises is { } up && w.Sets is { } down)
        {
            // Whichever comes next.
            var now = Clock.ToUniversalTime() + w.Offset;
            more.Add(now >= up && now < down ? "Sunset " + down.ToString(Times.Short, c) : "Sunrise " + up.ToString(Times.Short, c));
        }
        float each = (R - L) / Math.Max(1, more.Count);
        for (int i = 0; i < more.Count; i++) Middle(more[i], L + each * (i + 0.5f), top + 17, 12, a * 0.6);

        void Middle(string text, float mid, float y, float size, double k) => Text.Draw(g, text, mid - Text.Width(text, size, Semi) / 2, y, size, White, k, Semi);
    }

    /// <summary>A whole hour, as short as it can be: 14:00, or 2 PM.</summary>
    static string HourText(DateTime at, CultureInfo c) => at.ToString(Times.Short.Contains('H') ? "H:mm" : "h tt", c);
}
