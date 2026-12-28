using System.Globalization;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What is known about one share: its price, how much that is against the day before, and how it went.</summary>
public sealed record Quote(string Symbol, double Price, double Change, float[] Line)
{
    /// <summary>
    /// Reads what Twelve Data sends for a time series, newest first: the last price, the change against the last price of
    /// the day before, and the line. For one day the line is that day only. Null if there are no prices in it.
    /// </summary>
    public static Quote? Read(string symbol, IReadOnlyList<(string When, double Close)> newest, bool day)
    {
        if (newest.Count == 0) return null;
        static string Day(string when) => when.Length >= 10 ? when[..10] : when;
        var last = newest[0];
        var before = newest.FirstOrDefault(v => Day(v.When) != Day(last.When));
        double change = before.Close > 0 ? (last.Close - before.Close) / before.Close * 100 : 0;
        var line = newest.Where(v => !day || Day(v.When) == Day(last.When)).Select(v => (float)v.Close).Reverse().ToArray();
        return new(symbol, last.Close, change, line);
    }
}

/// <summary>The stocks widget, and choosing what is on it.</summary>
public sealed partial class NotchView
{
    public const int MostStocks = 6;
    public static readonly string[] PopularStocks = ["AAPL", "MSFT", "NVDA", "TSLA", "AMZN", "GOOGL", "META", "SPY", "QQQ"];
    public Editor StockName { get; } = new(false, 14);
    /// <summary>By symbol and then "1D" or "1M". Filled only while such a widget is on the desktop.</summary>
    public Dictionary<(string Symbol, string Range), Quote> Quotes { get; } = [];
    /// <summary>Why there are no prices, in a few words, or nothing.</summary>
    public string StockTrouble = "";

    public static string RangeOf(string more) => more == "1M" ? "1M" : "1D";

    /// <summary>A symbol as the exchanges write it, or nothing if it can't be one.</summary>
    public static string? Symbol(string typed)
    {
        var s = typed.Trim().ToUpperInvariant();
        return s.Length is >= 1 and <= 12 && s.All(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '/') ? s : null;
    }

    public bool AddStock(string typed)
    {
        if (Symbol(typed) is not { } s || Settings.Stocks.Contains(s) || Settings.Stocks.Count >= MostStocks) return false;
        Settings.Stocks = [.. Settings.Stocks, s];
        StockName.Text = "";
        _fading = true;
        return true;
    }

    public void DropStock(int i)
    {
        if ((uint)i >= (uint)Settings.Stocks.Count) return;
        Settings.Stocks = [.. Settings.Stocks.Where((_, n) => n != i)];
        _fading = true;
    }

    List<Entry> StockRows()
    {
        bool full = Settings.Stocks.Count >= MostStocks, keyed = Settings.StockKey != "";
        List<Entry> rows =
        [
            Link("stock key", "Price data", keyed ? "From Twelve Data, with your free key" : "Needs your own free key from Twelve Data. Copy it there and it is saved",
                keyed ? "Remove key" : "Get a free key", new(Do.StockKey, keyed ? 1 : 0)),
            new("stock add", "Add a stock", "", 58, (g, at, a) =>
            {
                var box = new SKRect(at.Right - WinIn - 220, at.MidY - 15, at.Right - WinIn, at.MidY + 15);
                Titled_(g, "Add a stock", full ? "Six is the most" : "Type its symbol, such as AAPL", at, a, box.Left - at.Left - WinIn - 12);
                Field(g, box, StockName, StockName.Text, "Symbol", a, new(Do.Window, WinStock), 66);
                Knob(g, new SKRect(box.Right - 68, box.Top + 2, box.Right - 2, box.Bottom - 2), "Add", a, new(Do.Window, WinStockAdd), !full && Symbol(StockName.Text) != null);
            }) { Words = "stocks shares symbol add" }
        ];
        Entry Chips(string key, string name, IReadOnlyList<string> all, Do what, bool marked) => new(key, name, "", 76, (g, at, a) =>
        {
            Write(g, name, at.Left + WinIn, at.Top + 22, 14, a, Mid);
            float room = at.Width - 2 * WinIn, each = Math.Min(96, (room - (all.Count - 1) * 6) / Math.Max(1, all.Count));
            for (int i = 0; i < all.Count; i++)
                Knob(g, SKRect.Create(at.Left + WinIn + i * (each + 6), at.Top + 36, each, 28), all[i], a, new(what, i), marked && Settings.Stocks.Contains(all[i]));
        }) { Words = "stocks " + name };
        if (Settings.Stocks.Count > 0) rows.Add(Chips("stock list", "On the widget (click one to remove it)", Settings.Stocks, Do.StockDrop, false));
        rows.Add(Chips("stock popular", "Popular", PopularStocks, Do.StockPick, true));
        int alerts = Settings.Find("Stock alerts");
        if (alerts >= 0) rows.Add(Of(alerts));
        return rows;
    }

    sealed partial class WidgetPen
    {
        void Stocks()
        {
            var range = RangeOf(w.More);
            var all = v.Settings.Stocks;
            if (v.Settings.StockKey == "") { Nothing("spark", "Stocks", "Add your free key in Settings, under Widgets"); return; }
            if (all.Count == 0) { Nothing("spark", "Stocks", "Choose stocks in Settings, under Widgets"); return; }
            int show = Math.Min(all.Count, Small ? 1 : Flat ? 3 : MostStocks);
            SKColor Up(double change) => change >= 0 ? new(48, 209, 88) : new(255, 99, 90);
            void Chart(Quote q, SKRect at)
            {
                if (q.Line.Length < 2) return;
                float low = q.Line.Min(), span = Math.Max(q.Line.Max() - low, 1e-6f);
                using var path = new SKPath();
                for (int i = 0; i < q.Line.Length; i++)
                {
                    float x = at.Left + at.Width * i / (q.Line.Length - 1), y = at.Bottom - at.Height * (q.Line[i] - low) / span;
                    if (i == 0) path.MoveTo(x, y); else path.LineTo(x, y);
                }
                using var line = Line(Up(q.Change), 1, 1.8f);
                g.DrawPath(path, line);
            }
            string Price(Quote? q) => q == null ? "–" : q.Price.ToString(q.Price >= 1000 ? "#,0" : "0.00", Culture);
            string Change(Quote? q) => q == null ? "" : (q.Change >= 0 ? "+" : "") + q.Change.ToString("0.00", Culture) + "%";
            if (Small)
            {
                var q = v.Quotes.GetValueOrDefault((all[0], range));
                Head(all[0]);
                if (q != null) { Chart(q, new SKRect(Side, 40, W - Side, H - 70)); Words(Change(q), Side, H - 22, 12.5f, 1, Semi, 0, Up(q.Change)); }
                Number("stock 0", Price(q), Side - 1, H - 42, Fit(Price(q), 26, W - 2 * Side, Semi));
                Can(SKRect.Create(W, H), Do.Stock, 0);
            }
            else
            {
                float top = 14, pitch = (H - top - 26) / show;
                for (int i = 0; i < show; i++)
                {
                    var q = v.Quotes.GetValueOrDefault((all[i], range));
                    float y = Base(top + i * pitch, pitch, 15);
                    Words(all[i], Side, y, 13, 1, Semi, 66);
                    if (q != null) Chart(q, new SKRect(Side + 76, top + i * pitch + 5, W - Side - 140, top + (i + 1) * pitch - 5));
                    Right(Price(q), W - Side - 62, y, 14, 1, Semi);
                    if (q != null) Right(Change(q), W - Side, y, 12, 1, Semi, 0, Up(q.Change));
                    Can(SKRect.Create(0, top + i * pitch, W, pitch), Do.Stock, i);
                }
            }
            var foot = v.StockTrouble != "" ? v.StockTrouble : "Data by Twelve Data";
            Middle(foot, W / 2, H - 8, 9.5f, _dim, Plain, W - 2 * Side);
        }
    }
}
