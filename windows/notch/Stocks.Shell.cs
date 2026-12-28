using System.Globalization;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace FaceUnlock.Notch;

/// <summary>Prices for the stocks widget, from Twelve Data with the person's own key.</summary>
sealed partial class Shell
{
    double _stocksAt = -999;
    bool _stocksBusy;
    readonly HashSet<(string, DateOnly)> _stockTold = [];

    static bool IsStockKey(string text) => text.Length is >= 24 and <= 64 && text.All(char.IsAsciiLetterOrDigit) && text.Any(char.IsAsciiDigit) && text.Any(char.IsAsciiLetter);

    void SetStockKey(string key)
    {
        settings.StockKey = Secret.Close(key);
        _view.StockTrouble = "";
        StocksChanged();
        Did("Stocks are ready");
    }

    void StocksChanged()
    {
        settings.Save();
        _stocksAt = -999;
        _widgetsAt = 0;
        _winDirty = true;
    }

    /// <summary>
    /// Only while such a widget is on the desktop, every quarter of an hour. The free key allows 8 questions a minute and
    /// 800 a day, so no more than 8 are asked at once, and only the symbols are sent.
    /// </summary>
    void StockPrices(double now)
    {
        if (_stocksBusy || now - _stocksAt < 15 * 60 || settings.StockKey == "" || Secret.Open(settings.StockKey) is not { } key) return;
        var widgets = settings.Widgets.Where(w => w.Kind == "stocks").ToList();
        if (widgets.Count == 0) return;
        var wanted = widgets.SelectMany(w => settings.Stocks.Take(w.Size == 0 ? 1 : w.Size == 2 ? 3 : NotchView.MostStocks).Select(s => (Symbol: s, Range: NotchView.RangeOf(w.More))))
            .Distinct().Take(8).ToArray();
        if (wanted.Length == 0) return;
        _stocksBusy = true;
        _stocksAt = now;
        Task.Run(async () =>
        {
            var got = new List<(string Range, Quote Quote)>();
            var trouble = "";
            try
            {
                using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                web.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "apikey " + key);
                foreach (var (symbol, range) in wanted)
                {
                    bool day = range == "1D";
                    var said = JsonNode.Parse(await web.GetStringAsync($"https://api.twelvedata.com/time_series?symbol={Uri.EscapeDataString(symbol)}&interval={(day ? "15min" : "1day")}&outputsize={(day ? 120 : 23)}"));
                    if ((string?)said?["status"] == "error")
                    {
                        int code = (int?)said["code"] ?? 0;
                        trouble = code == 401 ? "Twelve Data didn't accept the key" : code == 429 ? "Today's free prices are used up" : "No prices for " + symbol;
                        if (code is 401 or 429) break;
                        continue;
                    }
                    if (said?["values"] is not JsonArray values) continue;
                    var newest = values.Select(v => ((string?)v?["datetime"] ?? "", double.TryParse((string?)v?["close"], CultureInfo.InvariantCulture, out var c) ? c : 0)).Where(v => v.Item2 > 0).ToList();
                    if (Quote.Read(symbol, newest, day) is { } quote) got.Add((range, quote));
                }
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException or FormatException) { trouble = "No connection to Twelve Data"; }
            Later(() =>
            {
                _stocksBusy = false;
                _view.StockTrouble = trouble;
                foreach (var (range, q) in got)
                {
                    _view.Quotes[(q.Symbol, range)] = q;
                    // One word in the notch when a share has moved a lot today, once a day.
                    if (settings.StockAlerts && Math.Abs(q.Change) >= 5 && _stockTold.Add((q.Symbol, DateOnly.FromDateTime(DateTime.Now))))
                        Did($"{q.Symbol} {(q.Change > 0 ? "up" : "down")} {Math.Abs(q.Change):0.0}% today");
                }
                _widgetsAt = 0;
            });
        });
    }
}
