namespace FaceUnlock.Notch;

/// <summary>Starts the walkthrough: after the setup, after an update, and from the settings.</summary>
sealed partial class Shell
{
    bool _news;

    /// <summary>After an update it says so once, as soon as nothing is in the way.</summary>
    void Updated()
    {
        if (settings.Ran == Updates.Mine) return;
        if (settings.Ran != "" || settings.Welcomed)
        {
            // What wasn't looked at last time is still new.
            if (settings.NewsSeen || settings.Before == "") settings.Before = settings.Ran == "" ? "1.0" : settings.Ran;
            settings.NewsSeen = false;
            _news = true;
        }
        settings.Ran = Updates.Mine;
        settings.Save();
    }

    void TellNews()
    {
        if (!_news || PermitsFirst || Now < 3.5 || settings.SetUp < NotchView.SetupVersion || _view.Alert != null) return;
        if (_view.Route(settings.Before).Count > 0 ? Show(NotchView.UpdatedAlert(Updates.Mine), 20) : !_view.Open && !_view.Hidden && !_locked) _news = false;
        if (!_news && _view.Alert == null) Did("Updated to FaceNotch " + NotchView.Said(Updates.Mine) + " Beta");
    }

    void Tour(bool news)
    {
        // Without an update before, what the last versions brought.
        var route = _view.Route(news ? settings.Before != "" ? settings.Before : "1.12" : null);
        if (news && !settings.NewsSeen) { settings.NewsSeen = true; settings.Save(); }
        if (route.Count == 0) { Close(); _view.Say("Nothing new in this version", false, 3); return; }
        StopTyping();
        _view.Walk(route);
        Open(hold: 1);
    }

    /// <summary>Opens the settings window at what a stop tells about. The walkthrough goes on there.</summary>
    void ShowStop(int step)
    {
        if (step < 0 || step >= _view.Tour.Count) return;
        var route = _view.Tour.ToList();
        var stop = route[step];
        // Without the window, the notch has the setting itself.
        if (!ShowSettings()) { _view.Go(Page.Settings); if (stop.Row != "") _view.ShowRow(stop.Row); return; }
        _view.EndTour();
        Close();
        _winRoute = route;
        _win!.WindowStop(stop, step, route.Count);
        _dirty = _winDirty = true;
    }

    void TourStep(int to)
    {
        if (to >= NotchView.TourShow) { ShowStop(to - NotchView.TourShow); return; }
        if (to >= 100) { Tour(to == 101); return; }
        StopTyping();
        if (_view.TourTo(to)) return;
        if (to > 0) _did = "All set";
        Close();
    }
}
