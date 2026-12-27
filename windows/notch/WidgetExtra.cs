using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What the rates widget shows: how much of each other currency one of the first is, and on which day that was.</summary>
public sealed record Rates(string Base, DateOnly Day, List<(string Code, double One)> Others);

/// <summary>More widgets: the day gone by, the next event, the PC's rings, its network and disk, currency rates, and what Claude and Codex have used.</summary>
public sealed partial class NotchView
{
    public static readonly string[] Currencies = ["USD", "EUR", "GBP", "JPY", "CHF", "CAD", "AUD", "INR", "CNY", "BRL"];
    static readonly string[] Quoted = ["USD", "EUR", "GBP", "JPY"];
    /// <summary>The currency a rates widget counts in.</summary>
    public static string BaseOf(string more) => Currencies.Contains(more) ? more : "USD";
    /// <summary>The three it is compared with.</summary>
    public static string[] QuotesOf(string from) => [.. Quoted.Where(c => c != from).Take(3)];

    /// <summary>By the currency they count in. Filled only while such a widget is on the desktop.</summary>
    public Dictionary<string, Rates> RatesKnown { get; } = [];
    /// <summary>Bytes free and altogether on the drive Windows is on.</summary>
    public (long Free, long Total)? Space { get; set; }

    Meeting? NextEvent(DateTime now) => WidgetDays(now).FirstOrDefault();

    int? ExtraLooks(Widget w, DateTime now)
    {
        switch (w.Kind)
        {
            case "day": return HashCode.Combine(now.Date, (int)now.TimeOfDay.TotalMinutes / 5);
            case "next": { var m = NextEvent(now); return HashCode.Combine(Settings.Agenda == "", AgendaState, m?.Title, m?.Start, m == null ? "" : EventTime(m, now)); }
            case "rings": return HashCode.Combine((int)Math.Round(Load.Cpu * 100), (int)Math.Round(Load.Memory * 100));
            case "network": return PcPast.Net is { } net ? HashCode.Combine(Speed(net.Down), Speed(net.Up)) : 0;
            case "disk": return Space is { } s ? HashCode.Combine(s.Free / 1_000_000_000, s.Total) : 0;
            case "rates": return HashCode.Combine(RatesKnown.GetValueOrDefault(BaseOf(w.More)));
            case "usage": { var h = new HashCode(); foreach (var l in Limits) h.Add(l); return h.ToHashCode(); }
            default: return null;
        }
    }

    static string Gigabytes(long bytes) => bytes >= 1_000_000_000_000 ? $"{bytes / 1e12:0.0} TB" : $"{bytes / 1e9:0} GB";

    sealed partial class WidgetPen
    {
        /// <summary>A heading at the top, the same on all of these.</summary>
        void Head(string text) => Words(text, Side, Base(16, 17, 13), 13, _dim, Semi, W - 2 * Side);

        /// <summary>A ring that is filled up to a part, with its number in the middle.</summary>
        void Gauge(string key, float x, float y, float r, double? part, SKColor colour, string name)
        {
            using (var rail = Line(White, 0.16, 7)) g.DrawCircle(x, y, r, rail);
            using (var arc = Line(colour, 1, 7)) if (part is > 0.005) g.DrawArc(SKRect.Create(x - r, y - r, 2 * r, 2 * r), -90, 360 * (float)Math.Min(part.Value, 0.9999), false, arc);
            var text = part is { } p ? $"{p * 100:0}%" : "–";
            MiddleNumber(key, text, x, y + 15 * 0.3635f, 15);
            Middle(name, x, Base(y + r + 8, 15, 11.5f), 11.5f, _dim, Plain, 2 * r + 24);
        }

        void Day()
        {
            double part = now.TimeOfDay.TotalHours / 24;
            var left = TimeSpan.FromDays(1) - now.TimeOfDay;
            var more = left.TotalHours >= 1 ? $"{(int)left.TotalHours} h left" : $"{left.Minutes} min left";
            Head("Today");
            Number("day", $"{Math.Floor(part * 100):0}%", Side - 2, H / 2 + (Small ? 8 : 14), Small ? 44 : 52);
            Right(more, W - Side, H / 2 + (Small ? 34 : 14), 13, _dim, Semi);
            // One dash for each hour of the day.
            float room = W - 2 * Side, step = room / 24, y = H - 30;
            for (int i = 0; i < 24; i++)
            {
                using var dash = Ink(i < now.Hour ? Dawn_ : White, i < now.Hour ? 1 : i == now.Hour ? 0.6 : 0.18);
                g.DrawRoundRect(SKRect.Create(Side + i * step, y, Math.Max(2, step - 2.5f), 12), 2, 2, dash);
            }
        }

        void Next()
        {
            All(Do.Page, (int)Page.Calendar);
            var m = v.NextEvent(now);
            if (v.Settings.Agenda == "" || v.AgendaState == SignedOut) { Nothing("calendar", "Next event", "Click to connect your calendar"); return; }
            if (m == null) { Nothing("calendar", "Nothing coming up", "Your next event shows here"); return; }
            Head("Next up");
            using (var bar = Ink(DayHues[0], 1)) g.DrawRoundRect(SKRect.Create(Side, H / 2 - 18, 4, 36), 2, 2, bar);
            float x = Side + 13, room = W - x - 12;
            var lines = Text.Wrap(m.Title, 15, room, Small ? 2 : 1);
            float top = H / 2 - (lines.Count * 19 + 17) / 2f;
            for (int i = 0; i < lines.Count; i++) Words(lines[i], x, Base(top + i * 19, 19, 15), 15, 1, Semi, room);
            Words(EventTime(m, now), x, Base(top + lines.Count * 19 + 1, 16, 12), 12, _dim, Plain, room);
        }

        void Rings()
        {
            All(Do.Page, (int)Page.Quick);
            bool read = v.Load.Memory > 0;
            double? cpu = read ? v.Load.Cpu : null, memory = read ? v.Load.Memory : null;
            if (Small)
            {
                // One inside the other, as there is no room beside each other.
                float cx = W / 2, cy = 76;
                Arc_(cx, cy, 52, cpu, Blue); Arc_(cx, cy, 40, memory, Violet);
                MiddleNumber("ring cpu", cpu is { } c ? $"{c * 100:0}%" : "–", cx, cy - 1, 15);
                MiddleNumber("ring mem", memory is { } r ? $"{r * 100:0}%" : "–", cx, cy + 16, 13);
                Middle("Processor", cx, Base(H - 36, 14, 11), 11, 1, Plain, W - 16, Blue);
                Middle("Memory", cx, Base(H - 22, 14, 11), 11, 1, Plain, W - 16, Violet);
                return;
            }
            float ring = Flat ? 34 : 44, mid = Flat ? H / 2 - 9 : H / 2 - 8;
            Gauge("ring cpu", W * 0.28f, mid, ring, cpu, Blue, "Processor");
            Gauge("ring mem", W * 0.72f, mid, ring, memory, Violet, "Memory");

            void Arc_(float x, float y, float r, double? part, SKColor colour)
            {
                using (var rail = Line(White, 0.14, 8)) g.DrawCircle(x, y, r, rail);
                using var arc = Line(colour, 1, 8);
                if (part is > 0.005) g.DrawArc(SKRect.Create(x - r, y - r, 2 * r, 2 * r), -90, 360 * (float)Math.Min(part.Value, 0.9999), false, arc);
            }
        }

        void Network()
        {
            Head("Network");
            var net = v.PcPast.Net;
            string down = net is { } n ? Speed(n.Down) : "–", up = net is { } m ? Speed(m.Up) : "–";
            float half = (W - 2 * Side) / 2;
            if (Small)
            {
                One("Down", down, Side, H / 2 - 14, Leaf);
                One("Up", up, Side, H / 2 + 36, Blue);
                return;
            }
            One("Down", down, Side, H / 2 + 8, Leaf);
            One("Up", up, Side + half + 8, H / 2 + 8, Blue);

            void One(string name, string speed, float x, float y, SKColor colour)
            {
                Words(name, x, y - 22, 12, 1, Semi, 0, colour);
                float size = Fit(speed, Small ? 24 : 30, Small ? W - 2 * Side : half - 6, Semi);
                Number("net " + name, speed, x, y + 6, size);
            }
        }

        void Disk()
        {
            Head("Disk");
            if (v.Space is not { } s || s.Total <= 0) { Words("Reading…", Side, H / 2 + 6, 15, _dim); return; }
            double used = 1 - (double)s.Free / s.Total;
            Number("disk", Gigabytes(s.Free), Side - 1, H / 2 + (Small ? 8 : Flat ? 5 : 12), Small ? 34 : 44);
            Words("free of " + Gigabytes(s.Total), Side, H / 2 + (Small ? 30 : Flat ? 24 : 36), 12.5f, _dim, Plain, W - 2 * Side);
            Bar(Side, H - 26, W - 2 * Side, used, used > 0.9 ? Low_ : Blue);
        }

        void Money()
        {
            var from = BaseOf(w.More);
            var known = v.RatesKnown.GetValueOrDefault(from);
            Head("1 " + from);
            if (known != null && !Small) Right(known.Day.ToString("d MMM", Culture), W - Side, Base(16, 17, 13), 12, _dim);
            var codes = QuotesOf(from);
            float top = 44, pitch = (H - top - 14) / codes.Length;
            for (int i = 0; i < codes.Length; i++)
            {
                double one = known?.Others.FirstOrDefault(o => o.Code == codes[i]).One ?? 0;
                float y = Base(top + i * pitch, pitch, 15);
                Words(codes[i], Side, y, 13, _dim, Semi);
                var text = one > 0 ? one.ToString(one >= 100 ? "0.0" : "0.000", Culture) : "–";
                RightNumber("rate " + i, text, W - Side, y, 17);
            }
        }

        void Usage()
        {
            var all = v.Limits;
            if (all.Count == 0) { Nothing("spark", "Usage", "Claude's and Codex's limits show here once they are known"); return; }
            Head("Used");
            float y = 40;
            foreach (var l in all.Take(Small || Flat ? 1 : 2))
            {
                Words(l.Agent, Side, Base(y, 16, 12), 12, 1, Semi, W - 2 * Side);
                y += 19;
                if (l.Hours is { } h) One("5 hours", h);
                if (l.Week is { } week) One("Week", week);
                y += 3;
            }
            void One(string name, double used)
            {
                if (y > H - 24) return;
                Words(name, Side, Base(y, 14, 11), 11, _dim);
                Right($"{used:0}%", W - Side, Base(y, 14, 11), 11, 1, Semi);
                Bar(Side, y + 15, W - 2 * Side, used / 100, used >= 90 ? Low_ : Dawn_);
                y += 26;
            }
        }
    }
}
