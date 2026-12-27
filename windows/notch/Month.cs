using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>The calendar: the month at the left, and what comes next at the right.</summary>
public sealed partial class NotchView
{
    const float MonthW = 232, MonthH = 212, DayTall = 64;
    static readonly SKColor[] DayHues = [new(94, 168, 255), new(255, 122, 172), new(110, 226, 140)];

    /// <summary>The next ones, the running one first.</summary>
    List<Meeting> Upcoming { get { var now = Clock.ToUniversalTime(); return [.. Meetings.Where(m => m.End > now && m.Start > now.AddHours(-12)).Take(3)]; } }

    void Month(SKCanvas g, double a)
    {
        var today = DateOnly.FromDateTime(Clock);
        var c = CultureInfo.CurrentCulture;
        var box = SKRect.Create(L, PageTop, MonthW, MonthH);
        var first = new DateOnly(today.Year, today.Month, 1).AddMonths(Months);
        int start = (int)c.DateTimeFormat.FirstDayOfWeek;
        Arrive(g, Page.Calendar, 0, p =>
        {
            double k = a * p;
            Tile(g, box, 22, k, 0.09);
            Slide(g, "month", first, (was, to) => to.CompareTo(was), k, (g, month, x) => Text.Draw(g, c.TextInfo.ToTitleCase(month.ToString(month.Year == today.Year ? "MMMM" : "MMMM yyyy", c)), L + 14, Base(PageTop + 12, 17, 13), 13, White, x, Semi, 136));
            // Back to this month is only there while it's another one.
            double away = Seen("other month", Months != 0);
            int from = _hot.Count;
            Quietly(g, "Today", box.Right - 62, Base(PageTop + 12, 17, 12), k * away, Do.Today);
            if (Months == 0) _hot.RemoveRange(from, _hot.Count - from);
            Arrow(box.Right - 46, -1, k); Arrow(box.Right - 20, 1, k);
            for (int i = 0; i < 7; i++)
            {
                var name = c.DateTimeFormat.ShortestDayNames[(start + i) % 7];
                if (name.Length > 2 || c.TwoLetterISOLanguageName == "en") name = name[..1];
                Text.Draw(g, name, Column(i) - Text.Width(name, 11, SKFontStyleWeight.Normal) / 2, PageTop + 52.5f, 11, White, k * 0.62);
            }
            // A later month lies to the right.
            g.Save();
            g.ClipRoundRect(new SKRoundRect(box, 22), SKClipOperation.Intersect, true);
            Slide(g, "days", first, (was, to) => to.CompareTo(was), k, Days);
            g.Restore();
        });
        Ahead_(g, a);

        void Days(SKCanvas g, DateOnly from, double x)
        {
            int skip = ((int)from.DayOfWeek - start + 7) % 7, days = DateTime.DaysInMonth(from.Year, from.Month);
            // A month that touches six weeks gets them a little closer together.
            float row = (skip + days + 6) / 7 > 5 ? 22.5f : 26;
            for (int d = 1; d <= days; d++)
            {
                int at = skip + d - 1;
                float cx = Column(at % 7), cy = PageTop + (row < 26 ? 73 : 74.5f) + at / 7 * row;
                bool now = from.AddDays(d - 1) == today;
                if (now) Lit(g, SKRect.Create(cx - 13 * row / 26, cy - 13 * row / 26, row, row), row / 2, BlueLit, x);
                var text = d.ToString(c);
                bool free = (start + at % 7) % 7 is 0 or 6;
                Text.Draw(g, text, cx - Text.Width(text, 12, Semi) / 2, cy + 4.3f, 12, now && Settings.Accent != 0 ? Look.On(Accent) : White, x * (now || !free ? 1 : 0.62), Semi);
            }
        }
        static float Column(int i) => L + 28 + i * (MonthW - 56) / 6;
        void Arrow(float cx, int side, double k)
        {
            double hover = Hover(Do.Month, side);
            float cy = PageTop + 20.5f;
            var at = SKRect.Create(cx - 13, cy - 13, 26, 26);
            Push(g, at, Do.Month, side);
            using (var back = Ink(White, k * 0.14 * hover)) g.DrawCircle(cx, cy, 11, back);
            using (var line = Line(White, k * Lerp(0.7, 1, hover), 1.7)) { using var p = SKPath.ParseSvgPathData(side < 0 ? "M1.8 -4.4 L-2.4 0 L1.8 4.4" : "M-1.8 -4.4 L2.4 0 L-1.8 4.4")!; g.Translate(cx, cy); g.DrawPath(p, line); }
            g.Restore();
            Spot(at, Do.Month, side);
        }
    }

    void Ahead_(SKCanvas g, double a)
    {
        const float left = L + MonthW + Gap;
        bool has = Settings.Agenda != "", gone = AgendaState == SignedOut, waits = !has && Awaited == Do.Agenda;
        var all = Upcoming;
        double list = Seen("days ahead", has && !gone && all.Count > 0);
        int from = _hot.Count;
        if (list > 0.01) for (int n = 0; n < all.Count; n++)
        {
            int i = n;
            var m = all[i];
            var at = SKRect.Create(left, (float)Ease("day ahead " + m.Title + m.Start.Ticks, PageTop + i * (DayTall + Gap)), R - left, DayTall);
            double seen = a * list * Come("days ahead", m.Title + m.Start.Ticks);
            Arrive(g, Page.Calendar, i + 1, p =>
            {
                double k = seen * p;
                bool joins = m.Link != "" && m == Next;
                if (joins) Push(g, at, Do.Join); else g.Save();
                Tile(g, at, 20, k, 0.09 + (joins ? 0.05 * Hover(Do.Join) : 0));
                using (var bar = Ink(DayHues[i % 3], k)) g.DrawRoundRect(SKRect.Create(at.Left + 14, at.MidY - 16, 4, 32), 2, 2, bar);
                float x = at.Left + 28, room = at.Right - 12 - x;
                Text.Draw(g, m.Title, x, Base(at.Top + 15, 17, 13), 13, White, k, Semi, room);
                var time = m.Start.ToLocalTime().Date == Clock.Date && m.Start - Clock.ToUniversalTime() > TimeSpan.FromHours(1) ? $"{Times.Digits(m.Start.ToLocalTime())} to {Times.Digits(m.End.ToLocalTime())}" : Agenda.When(m, Clock) is var when && when.Length > 0 ? char.ToUpper(when[0]) + when[1..] : "";
                Turn(g, "day ahead " + i, joins ? time + ", join" : time, k, at, (words, s) => Text.Draw(g, words, x, Base(at.Top + 33, 15, 11.5f), 11.5f, White, s * 0.66, room: room));
                g.Restore();
                if (joins) Spot(at, Do.Join);
            });
        }
        if (list < 0.99) Arrive(g, Page.Calendar, 1, p =>
        {
            double k = a * p * (1 - list);
            var at = SKRect.Create(left, PageTop, R - left, MonthH);
            Tile(g, at, 22, k, 0.09);
            Icon(g, "calendar", at.MidX, at.Top + 44, 30, White, k * 0.9);
            bool bad = has && (gone || AgendaState == "Can't read it");
            string title = bad ? AgendaState : has ? "Nothing coming up" : "Your day, right here", more = has && !bad ? "for the next days" : waits ? SigningIn ? "Finish in your browser" : "Copy its secret address" : "From Google Calendar";
            Turn(g, "day title", title, k, at, (words, s) => Text.Draw(g, words, at.MidX - Math.Min(Text.Width(words, 13, Semi), at.Width - 16) / 2, at.Top + 84, 13, bad ? Red : White, s, Semi, at.Width - 15));
            Turn(g, "day more", more, k, at, (words, s) => Text.Draw(g, words, at.MidX - Math.Min(Text.Width(words, 11.5f, SKFontStyleWeight.Normal), at.Width - 16) / 2, at.Top + 102, 11.5f, White, s * 0.66, room: at.Width - 15));
            if (has && !gone) return;
            Pill(g, SKRect.Create(at.Left + 20, at.Top + 124, at.Width - 40, 34), gone ? "Sign in again" : waits ? "Open again" : SignsIn ? "Sign in" : "Connect", k, Do.Agenda, waits && !SigningIn && SignsIn ? 2 : 1, strong: true);
            if (!has && !waits && SignsIn) Quietly(g, "Use an address", at.MidX + Text.Width("Use an address", 12, Semi) / 2, at.Top + 184, k, Do.Agenda, 2);
        });
        if (has && !gone && all.Count > 0 && list < 0.99) _hot.RemoveAll(h => h.Hot.What == Do.Agenda);
    }
}
