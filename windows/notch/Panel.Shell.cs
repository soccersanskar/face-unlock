namespace FaceUnlock.Notch;

/// <summary>What the controls do on Windows: dragging the levels, the networks, Focus.</summary>
sealed partial class Shell
{
    // ---- brightness and volume, dragged from anywhere on them ----

    double _levelFrom, _levelX, _levelAt = double.MaxValue;
    bool _levelMoved;

    double LevelNow(Do what) => what == Do.Volume ? _view.Volume.Muted ? 0 : _view.Volume.Level : _view.Brightness ?? 0;
    void SetLevel(Do what, double level) { level = Math.Clamp(level, 0, 1); if (what == Do.Volume) SetVolume(level); else SetBrightness(level); }

    void HoldLevel(double x) => (_levelFrom, _levelX, _levelMoved, _levelAt) = (LevelNow(_down.What), x, false, Now + 0.55);

    void DragLevel(double x)
    {
        if (!_levelMoved && Math.Abs(x - _levelX) < 3) return;
        // From where it was taken, so that it doesn't jump by the first few points.
        if (!_levelMoved) (_levelMoved, _levelX, _levelAt) = (true, x, double.MaxValue);
        SetLevel(_down.What, _levelFrom + (x - _levelX) / NotchView.LevelWide);
    }

    /// <summary>A short click sets it to where the pointer is.</summary>
    void LeaveLevel(Do what, double x)
    {
        _levelAt = double.MaxValue;
        if (!_levelMoved && _view.LevelAt(what, x) is { } level) SetLevel(what, level);
    }

    /// <summary>Held without moving, the volume shows each app.</summary>
    void WatchLevel()
    {
        if (_down.What is not (Do.Volume or Do.Brightness)) { _levelAt = double.MaxValue; return; }
        if (Now < _levelAt || _levelMoved) return;
        _levelAt = double.MaxValue;
        if (_down.What != Do.Volume) return;
        _down = _view.Pressed = default;
        Native.ReleaseCapture();
        Act(new(Do.Mixer), 0);
        _dirty = true;
    }

    bool WheelLevel(double notches)
    {
        if (_view.Page is not (Page.Quick or Page.Music) || _view.Pointer is not { } p) return false;
        var what = _view.HitTest(p.X, p.Y).What;
        if (what is Do.SongVolume or Do.SongMute) { SetSongTo(_view.SongVolume + notches * 0.04); return true; }
        if (what == Do.Mute) what = Do.Volume;
        if (what is not (Do.Volume or Do.Brightness)) return false;
        SetLevel(what, LevelNow(what) + notches * 0.04);
        return true;
    }

    // ---- networks and devices ----

    void ShowLinks(int which)
    {
        if (which == 3)
        {
            var page = _view.Listing == 2 ? "ms-settings:bluetooth" : "ms-availablenetworks:";
            Close();
            Start(page);
            return;
        }
        _view.Listing = which;
        if (which == 1) LookAround();
    }

    void LookAround()
    {
        _view.Networks = null;
        Task.Run(async () =>
        {
            // First what Windows already knows, then what it finds within a few seconds.
            for (int i = 0; i < 2; i++)
            {
                var near = Wlan.Near(i == 0) ?? [];
                Later(() => { if (_view.Listing == 1) (_view.Networks, _dirty) = (near, true); });
                if (near.Count == 0 && i > 0) return;
                await Task.Delay(3500);
            }
        });
    }

    void JoinNetwork(int which)
    {
        if (_view.Networks is not { } all || which >= all.Count || all[which].Name == _view.Network) return;
        var net = all[which];
        // The password of a new one belongs into Windows' own window.
        if (!net.Known) { Close(); Start("ms-availablenetworks:"); return; }
        Task.Run(() =>
        {
            bool done = Wlan.Join(net.Name);
            Later(() => { if (done) { Did("Joining " + net.Name); _radiosAt = Now + 2; } else { Close(); Start("ms-availablenetworks:"); } });
        });
    }

    // ---- focus ----

    bool _focusLent;

    void SwitchFocus()
    {
        if (_view.Quiet)
        {
            _view.Timer.Reset();
            _held = 0;
            // Whoever has it on for every timer keeps it on.
            if (_focusLent) settings.Focus = false;
            Did("Focus is off");
        }
        else
        {
            _focusLent = !settings.Focus;
            settings.Focus = true;
            if (!_view.Timer.Running) _view.Timer.Start(DateTime.UtcNow);
            Did("Focus is on");
        }
        settings.Save();
    }
}
