using System.Runtime.InteropServices;

namespace FaceUnlock.Notch;

sealed partial class Shell
{
    bool _askingReset;

    /// <summary>Asks once, then clears the desktop of everything of ours and puts the old wallpaper back.</summary>
    void ResetDesktopAsked()
    {
        if (_askingReset) return;
        if (_view.Hanging >= 0) { Trouble("A wallpaper is still loading. Try again in a moment"); return; }
        _askingReset = true;
        try
        {
            const uint OkCancel = 1, Warning = 0x30, SecondIsDefault = 0x100, OnTop = 0x40000;
            string wall = settings.WallBefore != "" ? "the wallpaper you had before FaceNotch comes back" : "a FaceNotch wallpaper is replaced by Windows' own picture, as your earlier one wasn't kept";
            if (MessageBoxW(0, $"{(settings.WidgetsLocked ? "Widgets and the clock are locked, so they stay. Moving" : "All widgets and the desktop clock are removed, moving")} wallpapers stop, our dock switches off, and {wall}. Your saved looks stay.", "Reset desktop?", OkCancel | Warning | SecondIsDefault | OnTop) != 1) return;
        }
        finally { _askingReset = false; }
        if (_view.Hanging >= 0) return;
        if (MovingDesk) StopMoving(false);
        var (before, name, own) = (settings.WallBefore, settings.Wall, settings.WallOwn);
        _wallWanted = null;
        settings.ResetDesktop();
        _view.ForgetUndos();
        Changed();
        _deskAt = 0;
        _deskFresh = true;
        FollowWalls();
        Place(true);
        _view.Hanging = int.MaxValue;
        var t = new Thread(() =>
        {
            bool ours = false, back = false, plain = false;
            try
            {
                // A wallpaper they chose in Windows since is theirs, and stays.
                ours = Settings.HungByUs(Wall.Each().Select(x => x.File), WallFolder, name, own);
                if (ours) back = before != "" && Wall.Back(before);
                var windows = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), @"Web\Wallpaper\Windows\img0.jpg");
                if (ours && !back) plain = File.Exists(windows) && Wall.Put(windows);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or COMException or System.Security.SecurityException) { }
            Later(() =>
            {
                _view.Hanging = -1;
                // What was kept stays for another try, unless it's back or no longer wanted.
                if (back || !ours) settings.WallBefore = "";
                settings.Save();
                _dirty = _winDirty = true;
                if (ours && !back && !plain) Trouble("Reset, but not the wallpaper");
                else Did(plain ? "Desktop reset. Windows' own wallpaper is on" : "Desktop reset");
            });
        }) { IsBackground = true };
        t.SetApartmentState(ApartmentState.STA);
        t.Start();
    }
}
