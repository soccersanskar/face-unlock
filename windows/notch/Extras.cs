using System.Collections.Concurrent;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>Things only this Windows account can read back.</summary>
static class Secret
{
    public static string Close(string text) => Convert.ToBase64String(ProtectedData.Protect(Encoding.UTF8.GetBytes(text), null, DataProtectionScope.CurrentUser));
    public static string? Open(string kept)
    {
        try { return kept == "" ? null : Encoding.UTF8.GetString(ProtectedData.Unprotect(Convert.FromBase64String(kept), null, DataProtectionScope.CurrentUser)); }
        catch (Exception e) when (e is FormatException or CryptographicException) { return null; }
    }
}

// The window's part in the search box, Claude's answers, lyrics, dropped files, the icon by the clock, the location and updates.
sealed partial class Shell
{
    const uint TrayMessage = 0x8003;
    Tray _tray => _trayMade ??= new(_hwnd, TrayMessage);
    Tray? _trayMade;
    /// <summary>Tucked away by hand, until it's called back.</summary>
    bool _away;

    /// <summary>What was copied to be pasted in the settings shouldn't stay in the copy bar.</summary>
    void Unlist(string text)
    {
        foreach (var c in _copies.Clips.Where(c => c.Text.Trim() == text.Trim()).ToArray()) _copies.Forget(c.Id);
        _view.Clips = _copies.Clips;
    }

    // ---- shortcuts, the icon and its menu ----

    /// <summary>Whether Ctrl+Alt with this key types a letter, as AltGr does on many keyboards. Then it's left alone.</summary>
    static unsafe bool Letters(char key)
    {
        var state = stackalloc byte[256];
        state[0x11] = state[0x12] = 0x80;
        var into = stackalloc char[8];
        return ToUnicodeEx(key, 0, state, into, 8, 4, GetKeyboardLayout(0)) != 0; // 4 leaves the keyboard's own state as it is
    }
    [DllImport("user32.dll")] static extern unsafe int ToUnicodeEx(uint key, uint scan, byte* state, char* into, int size, uint flags, nint layout);
    [DllImport("user32.dll")] static extern nint GetKeyboardLayout(uint thread);

    void Shortcut(int which)
    {
        if (which == 4) { Tuck(!_away); return; }
        var page = which == 5 ? Page.Find : StartPage;
        if (_view.Open && (which == 3 || _view.Page == page)) { Close(); return; }
        Tuck(false);
        Open(page, 5);
    }

    void Tuck(bool away)
    {
        if (away == _away) return;
        if (away) Close();
        _away = away;
        _view.Hidden = away;
        _pollAt = 0;
        _dirty = true;
    }

    void Trayed(int what)
    {
        // A click, or Enter with the icon chosen by keyboard.
        if (what is 0x400 or 0x401) { bool open = _view.Open; Tuck(false); if (open) Close(); else Open(StartPage, 4); }
        else if (what == 0x7B) Menu(true);
    }

    const string UpdateLink = "update:";

    void Menu(bool tray)
    {
        nint menu = CreatePopupMenu(), screens = CreatePopupMenu(), places = CreatePopupMenu();
        void Item(nint to, int id, string text, bool ticked = false, bool off = false) => AppendMenuW(to, (ticked ? 8u : 0) | (off ? 3u : 0), id, text);
        string Keys(char key) => settings.OpenKeys ? "\tCtrl+Alt+" + key : "";
        // First what belongs to whatever was clicked.
        GetCursorPos(out var on);
        var (vx, vy) = InView(on);
        var row = tray ? [] : _view.RowMenu(vx, vy);
        for (int i = 0; i < row.Count; i++) Item(menu, 60 + i, row[i].Words);
        if (row.Count > 0) AppendMenuW(menu, 0x800, 0, null);
        Item(menu, 0, "FaceNotch " + NotchView.Said(Updates.Mine) + " Beta", off: true);
        AppendMenuW(menu, 0x800, 0, null);
        Item(menu, 10, "Open the notch" + Keys('N'));
        if (settings.Search || settings.QuickAsk) Item(menu, 11, (settings.QuickAsk ? "Search or ask Claude" : "Search") + Keys('K'));
        Item(menu, 12, (_away ? "Bring the notch back" : "Tuck the notch away") + Keys('H'));
        AppendMenuW(menu, 0x800, 0, null);
        Item(menu, 13, "Copy text from the screen" + (settings.WordKeys ? "\tCtrl+Alt+T" : ""));
        Item(menu, 14, "Pick a color" + (settings.ColorKeys ? "\tCtrl+Alt+C" : ""));
        if (_view.CanTape) Item(menu, 15, (_view.Tape is Taping.On or Taping.Starting ? "Stop recording" : "Record the screen") + (settings.TapeKeys ? "\tCtrl+Alt+R" : ""), off: _view.Tape == Taping.Saving);
        // The ready-made looks, then their own. The one that is on is ticked.
        nint looks = CreatePopupMenu();
        bool ticked = false;
        for (int i = 0; _view.LookAt(i) is { } look; i++)
        {
            if (i == ReadyLooks.All.Length) AppendMenuW(looks, 0x800, 0, null);
            bool current = !ticked && ReadyLooks.On(settings, look);
            ticked |= current;
            Item(looks, 100 + i, look.Name.Replace("&", "&&"), current);
        }
        AppendMenuW(menu, 0x10, looks, "Looks");
        Item(menu, 40, "Widgets and wallpapers");
        Item(menu, 41, "Reset desktop...");
        AppendMenuW(menu, 0x800, 0, null);
        Item(menu, 1, "Settings");
        Item(menu, 5, "Set up the notch...");
        if (Edition.Face) Item(menu, 2, "FaceNotch...");
        foreach (var (which, name) in new[] { (OnMain, "Main screen"), (OnSecond, "Second screen"), (OnAll, "All screens"), (OnPointers, "The one with the pointer") }) Item(screens, 20 + which, name, settings.Screen == which);
        for (int i = 0; i < 3; i++) Item(places, 30 + i, new[] { "Middle", "Left", "Right" }[i], settings.Place == i);
        AppendMenuW(menu, 0x10, screens, "Screen");
        AppendMenuW(menu, 0x10, places, "Place");
        Item(menu, 3, "Start with Windows", settings.StartWithWindows);
        if (Updates.Page != "") Item(menu, 6, _newer is { } n ? $"Update to {n.Version}" : "Look for updates");
        AppendMenuW(menu, 0x800, 0, null);
        Item(menu, 7, "Restart");
        Item(menu, 4, "Quit");
        GetCursorPos(out var p);
        SetForegroundWindow(_hwnd); // or the menu wouldn't close when clicking elsewhere
        _menu = true;
        int chosen = TrackPopupMenu(menu, 0x100 | 0x2 | (tray ? 0x20u : 0), p.X, p.Y, 0, _hwnd, 0);
        _menu = false;
        PostMessageW(_hwnd, 0, 0, 0);
        DestroyMenu(menu); // and those inside it
        switch (chosen)
        {
            case 10: Tuck(false); Open(StartPage, 4); break;
            case 11: Tuck(false); Open(Page.Find, 4); break;
            case 12: Tuck(!_away); break;
            case 13: GrabText(true); break;
            case 14: PickColor(true); break;
            case 15: Record(true); break;
            case 40: ShowDesktop(); break;
            case 41: ResetDesktopAsked(); break;
            case 1: Tuck(false); ShowSettings(); break;
            case 5: Tuck(false); Open(Page.Welcome); _view.WelcomeStep = 1; break;
            case 2: Close(); Start(Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "FaceUnlock.exe"))); break; // the notch has a folder of its own inside the app's
            case 3: settings.StartWithWindows = !settings.StartWithWindows; settings.Save(); Did(settings.StartWithWindows ? "Starts with Windows" : "Won't start with Windows"); break;
            case 6: if (_newer != null) GetUpdate(); else LookForUpdates(true); break;
            case 7: Start(Exe, "--restart"); _quit = true; break;
            case 4: _quit = true; break;
            case >= 100: ActLooks(new(Do.LookPick, chosen - 100)); break;
            case >= 60: Act(row[chosen - 60].Does, 0); _dirty = true; break;
            case >= 20 and <= 23: settings.Screen = chosen - 20; settings.Save(); Place(true); break;
            case >= 30 and <= 32: settings.Place = chosen - 30; settings.Save(); Place(true); break;
        }
    }

    static void Start(string what, string with)
    {
        try { Process.Start(new ProcessStartInfo(what, with) { UseShellExecute = true })?.Dispose(); } catch (System.ComponentModel.Win32Exception) { MessageBeep(0x30); }
    }

    // ---- the search box ----

    List<Found> _apps = [];
    double _appsAt = -1e9;
    CancellationTokenSource? _looking1;
    readonly BlockingCollection<Action> _shellWork = [];
    Thread? _shellThread;

    /// <summary>The list of apps and the search index are older parts of Windows that want a thread of their own.</summary>
    void OnShellThread(Action a)
    {
        if (_shellThread == null)
        {
            _shellThread = new Thread(() => { foreach (var next in _shellWork.GetConsumingEnumerable()) try { next(); } catch (Exception e) when (e is COMException or IOException or InvalidCastException) { } }) { IsBackground = true, Name = "Search" };
            _shellThread.SetApartmentState(ApartmentState.STA);
            _shellThread.Start();
        }
        _shellWork.Add(a);
    }

    /// <summary>Puts the caret in the box, so that typing can start at once.</summary>
    void GetReady(bool typing = true)
    {
        if (typing && !_view.Query.Focused) StartTyping(new(Do.Query), 0, 0);
        if (settings.Search && Now - _appsAt > 600)
        {
            _appsAt = Now;
            Finder.Downloads = DownloadsFolder();
            OnShellThread(() => { var all = Finder.Apps(); Later(() => { _apps = all; LookFor(); }); });
        }
        LookFor();
        _dirty = true;
    }

    void LookFor()
    {
        _looking1?.Cancel();
        var typed = _view.Query.Text.Trim();
        if (_view.Answering != Answering.No) return; // the box is for the next question now
        _view.Chosen = 0;
        if (typed == "")
        {
            _view.Results = !settings.Search ? [] : [.. settings.Used.OrderByDescending(u => u.Value).Select(u => _apps.FirstOrDefault(a => a.Open == u.Key) ?? (u.Key.StartsWith("shell:") || !File.Exists(u.Key) ? null : Finder.File(u.Key))).OfType<Found>().Take(5).Select(Pictured)];
            return;
        }
        var sum = Finder.Sum(typed);
        var apps = settings.Search ? Finder.Best(_apps, typed, settings.Used, 4) : [];
        Fill([]);
        if (!settings.Search || Finder.Query(typed) == null) return;
        var stop = _looking1 = new CancellationTokenSource();
        Task.Delay(140, stop.Token).ContinueWith(_ => OnShellThread(() =>
        {
            if (stop.IsCancellationRequested) return;
            var files = Finder.Best(Finder.Files(typed, stop.Token), typed, settings.Used, 4);
            Later(() => { if (!stop.IsCancellationRequested) Fill(files); });
        }), stop.Token, TaskContinuationOptions.OnlyOnRanToCompletion, TaskScheduler.Default);

        void Fill(List<Found> files)
        {
            var all = new List<Found>();
            if (sum != null) all.Add(new("sum", sum, "Copy", sum));
            bool ask = settings.QuickAsk;
            int room = 5 - all.Count - (ask ? 1 : 0);
            // Both kinds get a place if there are both.
            int some = Math.Min(files.Count, Math.Max(room - apps.Count, Math.Min(2, room)));
            all.AddRange(apps.Take(room - some));
            all.AddRange(files.Take(some));
            var question = new Found("ask", $"Ask Claude \"{typed}\"", _view.CanAsk ? "" : "Needs a key", typed);
            // Something that reads like a question comes first, unless there's an app that is called just that.
            if (ask) all.Insert((typed.EndsWith('?') || typed.Count(c => c == ' ') >= 3) && sum == null ? 0 : all.Count, question);
            _view.Results = [.. all.Select(Pictured)];
            _dirty = true;
        }
    }

    Found Pictured(Found f)
    {
        if (f.Kind is not ("app" or "file")) return f;
        if (_icons.TryGetValue(f.Open, out var known)) return f with { Icon = known };
        if (_icons.Count > 400) _icons.Clear();
        _icons[f.Open] = null;
        OnShellThread(() => { if (ShelfIcons.Load(f.Open) is { } icon) Later(() => { _icons[f.Open] = icon; _findDirty = true; _view.Results = [.. _view.Results.Select(r => r.Open == f.Open ? r with { Icon = icon } : r)]; }); });
        return f;
    }

    void Choose(int by)
    {
        int n = _view.Results.Count;
        if (_view.Answering != Answering.No) _view.Wheel(-by); else if (n > 0) _view.Chosen = (_view.Chosen + by + n) % n;
        _dirty = true;
    }

    void Enter()
    {
        _dirty = true;
        if (_view.Answering != Answering.No) { Ask(_view.Query.Text.Trim()); return; }
        if (_view.Chosen >= _view.Results.Count) return;
        var f = _view.Results[_view.Chosen];
        switch (f.Kind)
        {
            case "ask": Ask(f.Open); return;
            case "sum": if (_copies.Put(f.Open, _hwnd)) { Close(); _view.Say("Copied " + f.Open); } return;
        }
        settings.Used[f.Open] = settings.Used.GetValueOrDefault(f.Open) + 1;
        // The least used ones make way, so the list stays short.
        foreach (var old in settings.Used.OrderByDescending(u => u.Value).Skip(60).Select(u => u.Key).ToArray()) if (old != f.Open) settings.Used.Remove(old);
        settings.Save();
        // The window that was in front stays behind, so that the new one can come to the front.
        _before = 0;
        Start(f.Open);
        Close();
    }

    // ---- Claude's answers ----

#if NOAI
    CancellationTokenSource? _asking1 = null;
    static bool IsKey(string text) => false;
    void SetKey(string text) { }
    void Forget() { }
    void Ask(string question) { }
#else
    Answers? _claudeAnswers;
    CancellationTokenSource? _asking1;

    static bool IsKey(string text) => text.StartsWith("sk-ant-") && text.Length is >= 40 and <= 300 && !text.Any(char.IsWhiteSpace);

    void SetKey(string text)
    {
        _view.SetupTrouble = "";
        text = text.Trim();
        if (text != "" && !IsKey(text)) { Trouble("Copy your API key first. It starts with sk-ant-"); return; }
        if (text != "") Unlist(text);
        settings.Key = text == "" ? "" : Secret.Close(text);
        settings.Save();
        _view.CanAsk = text != "";
        Did(text != "" ? "API key saved" : "API key removed", Row("Claude API key"));
        Forget();
    }

    void Forget()
    {
        _asking1?.Cancel();
        _claudeAnswers = null;
        (_view.Answering, _view.Answer, _view.Asked, _view.Query.Text) = (Answering.No, "", "", "");
    }

    void Ask(string question)
    {
        if (question == "" || _view.Answering is Answering.Thinking or Answering.Writing) return;
        if (Secret.Open(settings.Key) is not { } key)
        {
            _view.CanAsk = false;
            StopTyping();
            Open(Page.Settings, 6);
            _view.GoGroup(Array.IndexOf(Settings.Groups, "AI"));
            return;
        }
        _looking1?.Cancel();
        var claude = _claudeAnswers ??= new(key, settings.Model);
        _asking1?.Dispose();
        var stop = _asking1 = new CancellationTokenSource();
        (_view.Asked, _view.Answer, _view.Answering, _view.Query.Text) = (question, "", Answering.Thinking, "");
        _view.ScrollToStart(Page.Find);
        _view.Results = [];
        Task.Run(async () =>
        {
            var wrong = await claude.Ask(question, sofar => Later(() => { if (_asking1 == stop && !stop.IsCancellationRequested) (_view.Answer, _view.Answering) = (sofar, Answering.Writing); }), stop.Token);
            Later(() =>
            {
                if (_asking1 != stop || _view.Answering == Answering.No) return;
                if (wrong == null) _view.Answering = Answering.Done;
                else if (wrong == "") { if (_view.Answer == "") Forget(); else _view.Answering = Answering.Done; }
                else (_view.Answer, _view.Answering) = (wrong, Answering.Failed);
                if (!_view.Open && wrong == null) _view.ShowAlert(new("", "Claude answered", _view.Answer, "answer:", null, "spark"), 7);
            });
        });
    }
#endif

    // ---- lyrics ----

    CancellationTokenSource? _lyricsStop;
    (string, string, int) _lyricsFor;
    readonly Dictionary<(string, string, int), IReadOnlyList<Sung>> _lyrics = [];

    void ReadLyrics()
    {
        if (!settings.Lyrics && !settings.Widgets.Any(w => w.Kind == "lyrics") || _view.Track is not { } t) return;
        var song = (t.Title, t.Artist, (int)Math.Round(t.Length.TotalSeconds));
        if (song == _lyricsFor && _view.Sung != null) return;
        if (song == _lyricsFor && _lyricsStop is { IsCancellationRequested: false }) return;
        _lyricsStop?.Cancel();
        _lyricsFor = song;
        _view.Sung = _lyrics.GetValueOrDefault(song);
        if (_view.Sung != null) return;
        var stop = _lyricsStop = new CancellationTokenSource();
        Task.Run(async () =>
        {
            IReadOnlyList<Sung> lines = [];
            bool through = true;
            try
            {
                // Skipping through songs shouldn't ask for every one of them. The length often comes a moment later too.
                await Task.Delay(900, stop.Token);
                lines = await Lyrics.Read(song.Title, song.Artist, song.Item3, stop.Token);
            }
            catch (OperationCanceledException) when (stop.IsCancellationRequested) { return; }
            catch (Exception) { through = false; } // no connection, or an answer that makes no sense
            Later(() =>
            {
                if (_lyricsFor != song) return;
                if (_lyrics.Count > 30) _lyrics.Clear();
                if (through) _lyrics[song] = lines;
                _view.Sung = lines;
            });
        });
    }

    // ---- files over the notch ----

    void DraggedOver(string[]? paths)
    {
        _view.Dropping = paths != null;
        if (paths != null) { ShowArriving(paths); _view.Choices = Converter.Choices(paths, settings.DropTools); Tuck(false); Open(Page.Shelf, 0.6); }
        _dirty = true;
    }

    void Dropped(string[] paths, Pt at)
    {
        int n = _view.ChoiceAt(InView(at).X);
        var what = n < _view.Choices.Count ? _view.Choices[n].What : DropDo.Keep;
        if (what == DropDo.Keep) { AddFiles(paths); return; }
        Change(what, paths);
    }

    void ZipAll() { if (settings.Files.Count > 0) Change(DropDo.Zip, [.. settings.Files]); }

    void Change(DropDo what, string[] paths)
    {
        Close();
        _view.Note(what switch { DropDo.Zip => "Zipping", DropDo.Shrink => "Making it smaller", _ => "Converting" }, false, 600, what == DropDo.Zip ? "zip" : what == DropDo.Shrink ? "shrink" : "swap");
        var spare = DownloadsFolder() ?? Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        Task.Run(() =>
        {
            try
            {
                var (made, words) = Converter.Run(what, paths, spare);
                Later(() =>
                {
                    foreach (var f in made.AsEnumerable().Reverse()) { settings.Files.RemoveAll(o => o.Equals(f, StringComparison.OrdinalIgnoreCase)); settings.Files.Insert(0, f); }
                    if (settings.Files.Count > 30) settings.Files.RemoveRange(30, settings.Files.Count - 30);
                    settings.Save();
                    LoadFiles();
                    _view.ShowAlert(new("", made.Count > 1 ? $"{made.Count} files" : Path.GetFileName(made[0]), words, made[0], null, "down", Button: "Show"), 7);
                });
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException or OutOfMemoryException)
            {
                // Words of our own are for the person. Windows' own are long and full of paths.
                var words = e.GetType() == typeof(IOException) && e.HResult == new IOException().HResult ? e.Message : e is FileNotFoundException or DirectoryNotFoundException ? "The file isn't there any more" : "Can't do that with this file";
                Later(() => _view.Say(words, true));
            }
        });
    }

    // ---- where this PC is ----

    void Locate()
    {
        if (_view.Locating) return;
        _view.SetupTrouble = _view.TownTrouble = "";
        _view.Locating = true;
#if WINDOWS
        // This runs on the window's own thread, and Windows may show a question.
        var asked = Whereabouts.Find();
#else
        var asked = Task.FromResult<(double Lat, double Lon)?>(null);
#endif
        Task.Run(async () =>
        {
            (double Lat, double Lon, string Name)? found = null;
            // Many PCs have location switched off, or nothing to find it with.
            try { if (await asked is { } at) found = (at.Lat, at.Lon, ""); } catch (Exception) { }
            found ??= await Weather.ByInternet();
            Later(() =>
            {
                _view.Locating = false;
                if (found is not { } here) { TownWrong("Type your town instead"); return; }
                (settings.Here, settings.Lat, settings.Lon, settings.HereName) = (true, here.Lat, here.Lon, here.Name);
                _view.Town.Text = settings.Town = settings.TownName = "";
                settings.Save();
                _view.Weather = null;
                _townAsked = true;
                _weatherAt = _pollAt = 0;
            });
        });
    }

    // ---- updates ----

    double _updateAt = 6, _toldAt = -1e9, _lookedAt = -1e9;
    int _updateTries;
    /// <summary>There is something to tell, as soon as nothing is in the way.</summary>
    bool _tell;
    Updates.Newer? _newer;
    bool _updating;

    /// <summary>A moment after starting then every 3 hours and after an unlock, or right now when asked.</summary>
    void LookForUpdates(bool asked = false)
    {
        if (Updates.Page == "" || _updating || !asked && (!settings.Updates || Now < _updateAt)) return;
        _updateAt = Now + 3 * 3600;
        if (asked) { Close(); _view.Note("Looking for updates", false, 20, "down"); _dirty = true; }
        Task.Run(async () =>
        {
            try
            {
                Updates.Tidy();
                var found = await Updates.Look();
                Later(() =>
                {
                    _lookedAt = Now;
                    _updateTries = 0;
                    bool news = found != null && found.Version != _newer?.Version;
                    _newer = found ?? _newer;
                    _view.Newer = _newer?.Version ?? "";
                    if (_newer != null && (news || asked)) { _tell = true; if (asked) _view.DropAlert(); TellUpdate(asked); }
                    else if (asked) _view.Say("You have the newest version", false, 3);
                });
            }
            catch (Exception) { Later(() => { _updateAt = Math.Min(_updateAt, Now + (++_updateTries < 6 ? 20 : 1800)); if (asked) _view.Say("Can't reach the update page", true, 4); }); }
        });
    }

    /// <summary>Soon after an unlock it looks as well, once the desktop is there, so the unlock doesn't wait for it. Not again within a quarter of an hour.</summary>
    void LookAfterUnlock() { if (Now - _lookedAt > 15 * 60) _updateAt = Math.Min(_updateAt, Now + 20); }

    /// <summary>Pops up once for every new version, and again after a start. After that it's one line on the home page.</summary>
    void TellUpdate(bool now = false)
    {
        if (!_tell || _updating || _newer is not { } to || !now && (_view.Alert != null || _view.Quiet)) return;
        if (!Show(NotchView.NewerAlert(to.Version), 15)) return;
        (_tell, _toldAt) = (false, Now);
    }

    void GetUpdate()
    {
        if (_newer is not { } to || _updating) return;
        if (_view.Tape != Taping.No) { Trouble("Stop the recording first"); return; }
        _updating = true;
        Close();
        _view.Note("Getting the update", false, 1800, "down");
        Task.Run(async () =>
        {
            int told = 0;
            string? wrong = null;
            try
            {
                if (!await Updates.Install(to, part => { if ((int)(part * 100) is var now && now >= told + 5) { told = now; Later(() => _view.Note($"Getting the update, {now}%", false, 1800, "down")); } })) wrong = "The update waits until you allow it";
            }
            catch (Exception e) { wrong = e is IOException && e.Message.StartsWith("The update") ? e.Message : "The update didn't come through"; }
            // The setup closes the notch by itself, and the new one opens.
            Later(() => { _updating = false; if (wrong != null) _view.Say(wrong, true); else _view.Note("Installing the update", false, 60, "down"); });
        });
    }
}
