using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// The window's part in recording the screen and picking a color.
sealed partial class Shell
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(nint hwnd, uint how);

    // ---- recording the screen ----

#if WINDOWS
    Recorder? _recorder;
#endif
    Alert? _taped; // told once the PC is unlocked again
    bool _tapeStops; // asked to stop before it had begun

    void ReadyToRecord()
    {
#if WINDOWS
        Task.Run(() =>
        {
            bool able = Recorder.Able;
            Later(() =>
            {
                if (!able) return;
                _recorder = new((file, wrong) => Later(() => Taped(file, wrong)));
                _recorder.Started += () => Later(() => { if (_view.Tape == Taping.Starting) (_view.Tape, _view.TapeSince) = (Taping.On, DateTime.UtcNow - _recorder.Length); });
                _view.CanTape = true;
            });
        });
#endif
    }

    /// <summary>Starts, or stops the one that runs.</summary>
    void Record(bool menu = false)
    {
        if (_view.Tape is Taping.On or Taping.Starting) { StopRecording(); return; }
        if (!_view.CanTape || _view.Tape != Taping.No || _locked) { MessageBeep(0x30); return; }
        bool wait = _view.Open || menu;
        _view.Tape = Taping.Starting;
        _tapeStops = false;
        _dirty = true;
        if (_view.Open) Close();
        // An open notch or menu shouldn't be in the first picture.
        Task.Delay(wait ? 420 : 1).ContinueWith(_ => Later(() =>
        {
            if (_tapeStops || _locked) { _view.Tape = Taping.No; return; }
#if WINDOWS
            var folder = Environment.GetFolderPath(Environment.SpecialFolder.MyVideos);
            if (folder == "") folder = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
            // The notch stays on the screen, but not in the film.
            foreach (var window in _twins.Select(t => t.Hwnd).Prepend(_hwnd)) SetWindowDisplayAffinity(window, 0x11);
            SetThreadExecutionState(0x80000003u);
            _recorder!.Start(_monitor, Path.Combine(folder, $"Recording {DateTime.Now:yyyy-MM-dd HH.mm.ss}.mp4"), settings.TapeSound);
#endif
        }));
    }

    void StopRecording()
    {
        if (_view.Tape is not (Taping.On or Taping.Starting)) return;
        _tapeStops = true;
        _view.Tape = Taping.Saving;
        _dirty = true;
#if WINDOWS
        _recorder?.Stop();
#endif
    }

    void Taped(string file, string? wrong)
    {
        _view.Tape = Taping.No;
        foreach (var window in _twins.Select(t => t.Hwnd).Prepend(_hwnd)) SetWindowDisplayAffinity(window, 0);
        SetThreadExecutionState(_view.Awake ? 0x80000003u : 0x80000000u);
        _dirty = true;
        if (!File.Exists(file)) { _view.Say(wrong ?? "The recording is gone", true); return; }
        var told = new Alert("", "Recording saved", wrong ?? "In " + (Path.GetFileName(Path.GetDirectoryName(file)) ?? "your videos"), file, null, "record", Button: "Show");
        if (_locked) { _taped = told; return; }
        if (_view.Open) Close();
        _view.ShowAlert(told, 9);
    }

    /// <summary>On the way out: a recording isn't lost by quitting.</summary>
    void FinishRecording()
    {
#if WINDOWS
        if (_view.Tape != Taping.No) _recorder?.Finish(TimeSpan.FromSeconds(12));
#endif
    }

    // ---- picking a color ----

    void PickColor(bool menu = false, bool own = false, bool desk = false)
    {
        if (_locked) return;
        if (Grab.Open) { Grab.Cancel(); return; }
        bool wait = _view.Open || menu;
        if (_view.Open) Close();
        Task.Delay(wait ? 420 : 1).ContinueWith(_ => Later(() =>
        {
            if (_locked || Grab.Open) return;
            if (!Grab.Pick(_view.Calm, settings.ColorAs, picked =>
            {
                if (own && desk)
                {
                    (settings.DeskOwn, settings.DeskColour) = (picked.Red << 16 | picked.Green << 8 | picked.Blue, Look.Own);
                    settings.Save();
                    _deskFresh = true;
                    Open(Page.Desktop, 4);
                    _view.DeskPart = 0;
                    Did("Saved", Settings.Find("Any other color"));
                    return;
                }
                if (own)
                {
                    // For the notch itself, so it goes back to where that was chosen.
                    (settings.Own, settings.Accent) = (picked.Red << 16 | picked.Green << 8 | picked.Blue, Look.Own);
                    settings.Save();
                    Open(Page.Settings, 4);
                    _view.GoGroup(0);
                    Did("Saved", Settings.Find("Your own color"));
                    return;
                }
                var words = Loupe.Write(picked, settings.ColorAs);
                if (_copies.Put(words, _hwnd)) _view.SayColor(words + " copied", picked); else Trouble("Another app holds the clipboard, try again");
                _dirty = true;
            })) Trouble("Can't look at the screen right now");
        }));
    }
}
