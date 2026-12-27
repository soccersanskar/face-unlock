using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// The window's part in the bars, the mirror, the controls, the stopwatch and the reminders.
sealed partial class Shell
{
    readonly Beat _beat = new();
    readonly float[] _levels = new float[Beat.Bands];
    bool _beating;
#if WINDOWS
    Mirror? _mirror;
#endif
    bool _mirroring;
    double _mirrorEnd;

    /// <summary>Listens and looks only for as long as that is on screen.</summary>
    void Attend()
    {
        bool hear = _view.WantsBeat && !_locked;
        if (hear != _beating)
        {
            _beating = hear;
            if (hear) _beat.Start(); else _beat.Stop();
            _view.Beat = hear ? _levels : null;
            Array.Clear(_levels);
        }
        bool look = _view.Open && _view.Page == Page.Mirror && !_locked && !_view.Hidden;
        if (look != _mirroring)
        {
            _mirroring = look;
            _mirrorEnd = Now;
#if WINDOWS
            if (look)
            {
                _view.MirrorTrouble = "";
                _mirror ??= new(
                    picture =>
                    {
                        // Only the newest one waits here, also while a menu holds up everything else.
                        if (Interlocked.Exchange(ref _pictured, picture) is { } missed) missed.Dispose(); else Later(() => Reflect(Interlocked.Exchange(ref _pictured, null)));
                    },
                    words => Later(() => { Reflect(null); _view.MirrorTrouble = words; }));
                _mirror.Start();
            }
            else _mirror?.Stop();
#else
            _view.MirrorTrouble = look ? "No camera found" : "";
#endif
        }
        // The last picture leaves together with its page.
        if (!_mirroring && _view.Reflection is { } old && Now - _mirrorEnd > 1) { _view.Reflection = null; old.Dispose(); }
    }

    SkiaSharp.SKImage? _pictured;

    void Reflect(SkiaSharp.SKImage? picture)
    {
        if (!_mirroring) { picture?.Dispose(); return; }
        var last = _view.Reflection;
        _view.Reflection = picture;
        last?.Dispose();
    }

    // ---- brightness, Wi-Fi and Bluetooth ----

    Brightness? _brightness;
    bool _controlsSeen;
    double _radiosAt;

    /// <summary>Reads how things are while the controls are open.</summary>
    void ReadControls()
    {
        bool seen = _view.Open && _view.Page == Page.Quick;
        if (seen && !_controlsSeen)
        {
            (_brightness ??= new(level => Later(() => { if (_down.What != Do.Brightness) _view.Brightness = level; }))).Follow();
            _radiosAt = 0;
        }
        _controlsSeen = seen;
#if WINDOWS
        if (!seen || Now < _radiosAt) return;
        _radiosAt = Now + 4;
        Task.Run(async () =>
        {
            double asked = Now;
            var r = await Radios.Read();
            // What was asked before a click doesn't count any more.
            Later(() => { if (asked >= _radioClicked) (_view.Wifi, _view.Network, _view.BluetoothOn) = (r.Wifi, r.Network, r.Bluetooth); });
        });
#endif
    }

    double _radioClicked = -1;

    void SetBrightness(double level)
    {
        _view.Brightness = level;
        _brightness?.Set(level);
        _dirty = true;
    }

    void SwitchRadio(bool bluetooth)
    {
        bool on = !((bluetooth ? _view.BluetoothOn : _view.Wifi) ?? false);
        var page = bluetooth ? "ms-settings:bluetooth" : "ms-settings:network-wifi";
        // Without its mouse or keyboard nobody could turn it on again, so that is left to Windows' own page.
        if (bluetooth && !on && _view.Gadgets.Any(d => d.Kind is "mouse" or "keyboard")) { Close(); Start(page); return; }
        if (bluetooth) _view.BluetoothOn = on; else (_view.Wifi, _view.Network) = (on, "");
        _radioClicked = Now;
        _radiosAt = Now + 2.5; // it takes a moment
#if WINDOWS
        Task.Run(async () => { bool done = await Radios.Turn(bluetooth, on); Later(() => { if (done) { Did($"{(bluetooth ? "Bluetooth" : "Wi-Fi")} is {(on ? "on" : "off")}"); return; } _radiosAt = 0; Close(); Start(page); }); });
#endif
    }

    // ---- stopwatch and reminders ----

    void AddReminder()
    {
        if (_view.Remind.Text.Trim() == "") return;
        // Those that have been told make way first.
        while (settings.Reminders.Count >= Reminder.Most && settings.Reminders.FindIndex(r => r.Said) is >= 0 and var told) settings.Reminders.RemoveAt(told);
        if (settings.Reminders.Count >= Reminder.Most) { MessageBeep(0x30); return; }
        var now = DateTime.Now;
        var (text, at) = Reminder.Read(_view.Remind.Text, now);
        settings.Reminders = [.. settings.Reminders.Append(new(text, (at ?? Reminder.Chosen(_view.Page == Page.Home ? NotchView.HomeRemindIn : _view.RemindIn, now)).ToUniversalTime())).OrderBy(r => r.At)];
        settings.Save();
        _view.Remind.Text = "";
        Did("Reminder set");
        _dirty = true;
    }

    /// <summary>One at a time, and only when it can be seen. Whatever came due while the PC was off is told as soon as it's back.</summary>
    void TellReminders()
    {
        if (_locked || _view.Hidden || _view.Open || _view.Quiet || _view.Alert != null) return;
        var now = DateTime.UtcNow;
        int i = settings.Reminders.FindIndex(r => !r.Said && r.At <= now);
        if (i < 0) return;
        var due = settings.Reminders[i];
        settings.Reminders[i] = due with { Said = true };
        settings.Save();
        var late = now - due.At > TimeSpan.FromMinutes(2) ? "Was for " + Reminder.Clock(due.At.ToLocalTime(), DateTime.Now) : "Reminder";
        _view.ShowAlert(new("", due.Text, late, "reminder:", null, "bell"), 12);
        Chime.Up(settings.Tone);
        _dirty = true;
    }
}
