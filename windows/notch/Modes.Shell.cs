using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// The window's part in recording the screen, picking a color, and the profiles.
sealed unsafe partial class Shell
{
    [DllImport("user32.dll")] static extern bool SetWindowDisplayAffinity(nint hwnd, uint how);
    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out int process);
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern bool QueryFullProcessImageNameW(nint process, int flags, char* name, ref int size);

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

    void PickColor(bool menu = false, bool own = false)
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

    // ---- profiles ----

    readonly Pilot _pilot = new();
    nint _frontWas;
    ProfileApp? _front;

    /// <summary>Looks which app is in use, and changes along with it.</summary>
    void FollowApp(nint front)
    {
        if (front != _frontWas)
        {
            _frontWas = front;
            _front = front == 0 || front == _hwnd || Grab.Open ? null : AppOf(front);
            if (_front != null) _view.InFront = _front;
        }
        // Nothing changes under the pointer.
        if (_view.Open || _menu || Grab.Open || !settings.FollowApps) return;
        if (_pilot.Look(settings, _front?.Exe, Now) is { } to) { Turn(to); if (!_view.Hidden) _view.Say(Profile.All[to].Name); }
    }

    static ProfileApp? AppOf(nint window)
    {
        GetWindowThreadProcessId(window, out int id);
        if (id == 0 || id == Environment.ProcessId) return null;
        nint process = OpenProcess(0x1000, false, id); // enough to ask for its name
        if (process == 0) return null;
        string path;
        try
        {
            var name = stackalloc char[1024];
            int size = 1024;
            path = QueryFullProcessImageNameW(process, 0, name, ref size) ? new string(name, 0, size) : "";
        }
        finally { CloseHandle(process); }
        var exe = Path.GetFileName(path).ToLowerInvariant();
        // The desktop, the taskbar and the search, and the one window that all Store apps share.
        if (exe is "" or "explorer.exe" or "applicationframehost.exe" or "searchhost.exe" or "startmenuexperiencehost.exe" or "shellexperiencehost.exe" or "lockapp.exe" or "faceunlock.exe") return null;
        string words = "";
        try { words = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? ""; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return new(exe, words != "" ? words : Path.GetFileNameWithoutExtension(path));
    }

    void ChooseProfile(int to)
    {
        settings.Chosen = to;
        _pilot.ByHand((_front ?? _view.InFront)?.Exe);
        bool other = to != settings.Active;
        Turn(to);
        settings.Save();
        if (other) Did(Profile.All[to].Name);
    }

    void Turn(int to)
    {
        if (to == settings.Active || to < 0 || to >= Profile.All.Length) return;
        bool alerts = settings.Alerts;
        _view.Melt();
        settings.Turn(to);
        if (settings.Alerts != alerts) AskForAlerts();
        settings.Save();
        if (settings.Lyrics && _view.Sung == null) ReadLyrics();
        _view.Go(_view.Page); // that page may be off here
        Place(true);
        _pollAt = 0;
        _dirty = true;
    }

    void ProfileWithApp(int which)
    {
        if (_view.InFront is not { } app || which <= 0 || which >= settings.Profiles.Count) return;
        var apps = settings.Profiles[which].Apps;
        bool had = apps.RemoveAll(a => a.Exe == app.Exe) > 0;
        // An app belongs to one profile only.
        foreach (var p in settings.Profiles) p.Apps.RemoveAll(a => a.Exe == app.Exe);
        if (!had) apps.Add(app);
        settings.Save();
        _pilot.ByHand(null);
        Did(had ? $"{app.Name} removed" : $"{Profile.All[which].Name} with {app.Name}");
    }
}
