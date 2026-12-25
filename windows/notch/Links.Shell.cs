namespace FaceUnlock.Notch;

/// <summary>Settings that need something from elsewhere open the page that has it, and take it from there by themselves.</summary>
sealed partial class Shell
{
    Do _awaits;
    double _awaitTill, _allowTill;

    static string PageOf(Do what) => what == Do.Key ? "https://platform.claude.com/settings/keys" : "https://calendar.google.com/calendar/u/0/r/settings";
    static bool Fits(Do what, string text) => what == Do.Key ? IsKey(text.Trim()) : Agenda.Address(text) != null;

    /// <summary>What was copied already is taken at once. Otherwise its page opens, and the next right thing that is copied is it.</summary>
    void Await(Do what)
    {
        if (Copies.Text(_hwnd) is var had && Fits(what, had)) { Take(what, had); return; }
        (_awaits, _awaitTill, _view.Awaited) = (what, Now + 900, what);
        bool setup = _view.Page == Page.Welcome || _view.Touring;
        if (!setup) Close();
        Start(PageOf(what));
        if (!setup) Show(what == Do.Key ? new("", "Create a key and copy it", "The notch saves it by itself", "awaited:", null, "copy") : new("", "Copy the calendar's secret address", "Pick your calendar, then Integrate calendar", "awaited:", null, "calendar"), 14);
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
        if (what == Do.Key) SetKey(text); else SetAgenda(text);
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
        settings.Save();
        Did("Notifications are on");
#endif
    }
}
