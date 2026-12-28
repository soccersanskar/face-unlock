namespace FaceUnlock.Notch;

/// <summary>What the newer widgets need from the PC and from outside, and changing one in Settings.</summary>
sealed partial class Shell
{
    double _diskAt = -999;

    /// <summary>Only for widgets that are there. The disk is looked at once a minute, stock prices every quarter of an hour.</summary>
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
        StockPrices(now);
    }

    /// <summary>One of the choices of a widget was pressed in Settings.</summary>
    void StyleWidget(int which)
    {
        var view = _win ?? _view;
        view.Settings.Widgets = settings.Widgets;
        if (view.StyledWidget is not { } was) return;
        if (which / 100 == NotchView.StyleRemove) { DropWidget(was.Id, was.Kind); return; }
        if (which / 100 == NotchView.StyleBase) { _stocksAt = -999; }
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
