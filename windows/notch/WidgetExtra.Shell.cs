using System.Globalization;
using System.Net.Http;
using System.Text.Json.Nodes;

namespace FaceUnlock.Notch;

/// <summary>What the newer widgets need from the PC and from outside, and changing one in Settings.</summary>
sealed partial class Shell
{
    double _diskAt = -999, _ratesAt = -999;
    bool _ratesBusy;

    /// <summary>Only for widgets that are there. The disk is looked at once a minute, the rates a few times a day.</summary>
    void WidgetExtras(double now)
    {
        bool card = _winShown && _win?.OnWidgetsPage == true;
        if (now - _diskAt > 60 && (card || settings.Widgets.Any(w => w.Kind == "disk")))
        {
            _diskAt = now;
            try
            {
                var drive = new DriveInfo(Path.GetPathRoot(Environment.SystemDirectory) is { Length: > 0 } root ? root : "C:\\");
                _view.Space = (drive.AvailableFreeSpace, drive.TotalSize);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { }
        }
        if (_ratesBusy || now - _ratesAt < 6 * 3600) return;
        var wanted = settings.Widgets.Where(w => w.Kind == "rates").Select(w => NotchView.BaseOf(w.More)).Distinct().ToArray();
        if (wanted.Length == 0) return;
        _ratesBusy = true;
        Task.Run(async () =>
        {
            var got = new List<Rates>();
            try
            {
                // Rates of the European Central Bank. Only the names of the currencies are sent.
                using var web = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
                foreach (var from in wanted)
                {
                    var said = JsonNode.Parse(await web.GetStringAsync($"https://api.frankfurter.dev/v1/latest?base={from}&symbols={string.Join(',', NotchView.QuotesOf(from))}"));
                    if (said?["rates"] is JsonObject all && DateOnly.TryParse((string?)said["date"], CultureInfo.InvariantCulture, out var day))
                        got.Add(new(from, day, [.. all.Select(p => (p.Key, (double)p.Value!))]));
                }
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or System.Text.Json.JsonException or InvalidOperationException or FormatException) { }
            Later(() =>
            {
                _ratesBusy = false;
                // Without the internet it is tried again in ten minutes.
                _ratesAt = got.Count == wanted.Length ? Now : Now - 6 * 3600 + 600;
                foreach (var one in got) _view.RatesKnown[one.Base] = one;
                _widgetsAt = 0;
            });
        });
    }

    /// <summary>One of the choices of a widget was pressed in Settings.</summary>
    void StyleWidget(int which)
    {
        var view = _win ?? _view;
        view.Settings.Widgets = settings.Widgets;
        if (view.StyledWidget is not { } was) return;
        if (which / 100 == NotchView.StyleRemove) { DropWidget(was.Id, was.Kind); return; }
        if (which / 100 == NotchView.StyleBase) { _ratesAt = -999; }
        if (view.Restyled(which) is { } now) Restyle(was, now);
    }

    /// <summary>Puts what a page of the notch shows onto the desktop, as its widget.</summary>
    void PinPage(Page page)
    {
        if (NotchView.PinKind(page) is not { } kind) return;
        if (settings.Widgets.Any(w => w.Kind == kind)) { Did("Already on your desktop"); return; }
        AddFree(kind);
        Did("Pinned to your desktop");
    }
}
