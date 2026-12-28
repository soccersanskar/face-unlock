namespace FaceUnlock.Notch;

/// <summary>Settings that need something from elsewhere open the page that has it, and take it from there by themselves.</summary>
sealed partial class Shell
{
    Do _awaits;
    double _awaitTill, _allowTill;

    string PageOf(Do what) => what == Do.StockKey ? "https://twelvedata.com/pricing" : what == Do.Mail ? Mail.Pages(_mailPending).Password : what == Do.Key ? "https://platform.claude.com/settings/keys" : "https://calendar.google.com/calendar/u/0/r/settings";
    static bool Fits(Do what, string text) => what == Do.StockKey ? IsStockKey(text.Trim()) : what == Do.Mail ? Mail.AppPassword(text) != null : what == Do.Key ? IsKey(text.Trim()) : Agenda.Address(text) != null;

    /// <summary>First the steps. Asked again while it's already waiting, the browser opens at once.</summary>
    void Connect(Connects what)
    {
        var waits = what == Connects.Key ? Do.Key : Do.Agenda;
        if (_view.Awaited == waits) { if (what == Connects.Google) SignIn(); else Await(waits); return; }
        _view.Connecting = what;
        Open(Page.Guide, 60);
        _view.Go(Page.Guide);
        _dirty = true;
    }

    // ---- signing in with Google ----

    const string ByGoogle = "google:";
    readonly Google? _google = Google.Ours;
    CancellationTokenSource? _signing;
    string? GoogleToken => _google != null && AgendaAddress is { } kept && kept.StartsWith(ByGoogle) ? kept[ByGoogle.Length..] : null;

    /// <summary>Opens Google's page. When the person is through there, the browser tells the notch, and nothing has to be copied.</summary>
    void SignIn()
    {
        _signing?.Cancel();
        var stop = _signing = new(TimeSpan.FromMinutes(10));
        _awaits = Do.None;
        (_view.Awaited, _view.SigningIn) = (Do.Agenda, true);
        bool setup = _view.Page == Page.Welcome || _view.Touring;
        if (!setup) Close();
        void Done(Action then) => Later(() =>
        {
            if (_signing != stop) return; // started over since
            _signing = null;
            if (_view.SigningIn) (_view.Awaited, _view.SigningIn) = (Do.None, false);
            _view.DropAlert();
            then();
        });
        Task.Run(async () =>
        {
            try
            {
                var token = await _google!.SignIn(page => Later(() => Start(page)), stop.Token);
                Done(() => { if (token != null) Keep(ByGoogle + token); });
            }
            catch (OperationCanceledException) { Done(() => { }); }
            catch (Exception e) { Done(() => Trouble(e is HttpRequestException { StatusCode: null } ? "Can't get online. Try again in a minute" : "Google didn't let it in. Try again")); }
        });
        if (!setup) Show(new("", "Sign in to Google", "If it warns: Advanced, then Go to FaceNotch", "awaited:", null, "calendar"), 20);
        _dirty = true;
    }

    /// <summary>What was copied already is taken at once. Otherwise its page opens, and the next right thing that is copied is it.</summary>
    void Await(Do what)
    {
        _signing?.Cancel();
        (_signing, _view.SigningIn) = (null, false);
        if (Copies.Text(_hwnd) is var had && Fits(what, had)) { Take(what, had); return; }
        (_awaits, _awaitTill, _view.Awaited) = (what, Now + 900, what);
        bool setup = _view.Page == Page.Welcome || _view.Touring;
        if (!setup) Close();
        Start(PageOf(what));
        if (!setup) Show(what == Do.StockKey ? new("", "Make a free account and copy your key", "The notch saves it by itself", "awaited:", null, "copy") : what == Do.Mail ? new("", "Make an app password and copy it", "The notch saves it by itself", "awaited:", null, "copy") : what == Do.Key ? new("", "Create a key and copy it", "The notch saves it by itself", "awaited:", null, "copy") : new("", "Copy the calendar's secret address", "Pick your calendar, then Integrate calendar", "awaited:", null, "calendar"), 14);
        _dirty = true;
    }

    /// <summary>Something was copied. Whether it was what a setting waits for.</summary>
    bool Awaited()
    {
        if (_awaits == Do.None) return false;
        if (Now > _awaitTill) { (_awaits, _view.Awaited) = (Do.None, Do.None); return false; }
        var text = Copies.Text(_hwnd);
        if (!Fits(_awaits, text)) return false;
        Take(_awaits, text);
        return true;
    }

    void Take(Do what, string text)
    {
        (_awaits, _view.Awaited) = (Do.None, Do.None);
        _view.DropAlert();
        if (what == Do.StockKey) SetStockKey(text.Trim()); else if (what == Do.Mail) SetMail(Mail.AppPassword(text) ?? "", text); else if (what == Do.Key) SetKey(text); else SetAgenda(text);
    }

    double _allowAt;
    /// <summary>Notifications were refused, and Windows' page for them was opened. Once they're allowed there, the switch goes on.</summary>
    void AllowedYet()
    {
#if WINDOWS
        if (Now > _allowTill || Now < _allowAt || settings.Alerts) return;
        _allowAt = Now + 1.5;
        if (!Alerts.IsAllowed) return;
        _allowTill = 0;
        settings.Alerts = true;
        _view.AlertsRefused = false;
        settings.Save();
        Did("Notifications are on");
#endif
    }
}
