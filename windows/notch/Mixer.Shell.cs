using SkiaSharp;

namespace FaceUnlock.Notch;

// The window's part in the volume of each app, and in copying words from the screen.
sealed partial class Shell
{
    Apps? _mixer;
    bool _mixing, _freshApps;
    string? _heldApp;
    double _appSet;

    /// <summary>Follows the apps while their page is open.</summary>
    void ReadApps()
    {
        bool on = _view.Open && _view.Page == Page.Mixer && !_locked;
        if (on == _mixing) return;
        _mixing = on;
        _freshApps = on; // the order starts afresh, but what it showed last stays until then
        (_mixer ??= new(now => Later(() =>
        {
            if (!_mixing) return;
            _view.Apps = AppVolume.Merge(_freshApps ? null : _view.Apps, now, _down.What == Do.AppVolume || Now - _appSet < 0.5 ? _heldApp : null);
            _freshApps = false;
        }))).Follow(on);
    }

    void HoldApp(int n, double x)
    {
        if (_view.Apps is not { } apps || n >= apps.Count) return;
        _heldApp = apps[n].Id;
        SetApp(x);
    }

    void SetApp(double x)
    {
        if (_heldApp is not { } id) return;
        double level = NotchView.AppVolumeAt(x);
        _mixer?.Set(id, level);
        ShowApp(id, a => a with { Level = level, Muted = false });
    }

    void MuteApp(int n)
    {
        if (_view.Apps is not { } apps || n >= apps.Count) return;
        var app = apps[n];
        _heldApp = app.Id;
        _mixer?.Mute(app.Id, !app.Muted);
        ShowApp(app.Id, a => a with { Muted = !app.Muted });
    }

    void ShowApp(string id, Func<AppVolume, AppVolume> change)
    {
        _view.Apps = [.. (_view.Apps ?? []).Select(a => a.Id == id ? change(a) : a)];
        _appSet = Now;
        _dirty = true;
    }

    // ---- words on the screen ----

    /// <summary>Freezes the screens to drag a box over them. An open notch or menu gets out of the way first.</summary>
    void GrabText(bool menu = false)
    {
        if (_locked) return;
        if (Grab.Open) { Grab.Cancel(); return; }
        if (!_view.Open && !menu) { StartGrab(); return; }
        if (_view.Open) Close();
        Task.Delay(420).ContinueWith(_ => Later(StartGrab));
    }

    void StartGrab()
    {
        if (_locked || Grab.Open) return;
        if (!Grab.Start(_view.Calm, picture => { if (picture != null) ReadWords(picture); })) Trouble("Can't look at the screen right now");
    }

    void ReadWords(SKBitmap picture) => Task.Run(async () =>
    {
        string? words = null;
        bool failed = false;
        using (picture)
#if WINDOWS
            try { words = await Reader.Read(picture); } catch (Exception) { failed = true; }
#else
            failed = await Task.FromResult(true);
#endif
        Later(() =>
        {
            if (_locked) return;
            if (failed) Trouble("Couldn't read that");
            else if (words == null) { Trouble("Windows needs a language with text reading"); Start("ms-settings:regionlanguage"); }
            else if (words == "") Trouble("No words found there");
            else if (!_copies.Put(words, _hwnd)) Trouble("Another app holds the clipboard, try again");
            else if (_view.Hidden || _view.Open || _view.Alert != null) _view.Say("Text copied");
            // Asked for by hand, so it also shows during a focus timer.
            else { _view.ShowAlert(new("", "Text copied", words.Replace('\n', ' '), "copied:", null, "copy"), 4); _dirty = true; }
        });
    });
}
