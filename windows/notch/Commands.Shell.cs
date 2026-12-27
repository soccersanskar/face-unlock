using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// The window's part in voice commands: the shortcut, listening, and doing what was asked.
sealed partial class Shell
{
    /// <summary>The shortcut that starts listening, and Esc while there is something to leave.</summary>
    const int TalkHotKey = 50, EscHotKey = 51;

    Ears? _ears;
    /// <summary>Goes up with every start and stop, so that an answer that comes late is dropped.</summary>
    int _talkRun;
    bool _talking, _escKey;
    int _talkKey = -1;
    readonly Lately _lately = new();
    bool _hearsClips;

    // ---- keys and what was copied ----

    /// <summary>Called on every round of the loop.</summary>
    void FollowTalk()
    {
        if (_talking && (!_view.Open || _view.Page != Page.Talk || _locked)) EndTalk();
        // Esc belongs to the window in front, so it is only taken while there is something here to leave.
        bool esc = !_locked && (_talking || _view.Open && _view.Page == Page.Music && _view.HeardShows && _inside);
        if (esc != _escKey)
        {
            if (esc) _escKey = RegisterHotKey(_hwnd, EscHotKey, 0x4000, 0x1B);
            else { UnregisterHotKey(_hwnd, EscHotKey); _escKey = false; }
        }
        if (_hearsClips != settings.Commands)
        {
            _hearsClips = settings.Commands;
            if (_hearsClips) HearClipboard(); else _lately.Clear();
        }
    }

    void TalkKeys()
    {
        int want = settings.Commands && settings.TalkKey is >= 0 and < 3 ? settings.TalkKey : -1;
        if (want == _talkKey) return;
        UnregisterHotKey(_hwnd, TalkHotKey);
        // The copy bar has Ctrl+Alt+V unless voice commands were given it.
        if (want == 2 && _hotkey) { UnregisterHotKey(_hwnd, 1); _hotkey = false; }
        _talkKey = want;
        if (want == 0) RegisterHotKey(_hwnd, TalkHotKey, 0x1 | 0x2 | 0x4000, 0xBF);   // Ctrl+Alt and the / key
        else if (want == 1 && !Letters('J')) RegisterHotKey(_hwnd, TalkHotKey, 0x1 | 0x2 | 0x4000, 'J');
        else if (want == 2) RegisterHotKey(_hwnd, TalkHotKey, 0x1 | 0x2 | 0x4 | 0x4000, 'V');
    }

    /// <summary>Text only, in memory only, and never what a password manager marks as private.</summary>
    void HearClipboard()
    {
        if (settings.Commands) _lately.Add(Copies.TextToKeep(_hwnd));
    }

    void Escape()
    {
        if (_talking) { Close(); EndTalk(); }
        else if (_view.HeardShows) { _view.PutAwayHeard(); _dirty = true; }
    }

    // ---- listening ----

    /// <summary>The shortcut and the microphone: starts, and a second time stops.</summary>
    void Talk()
    {
        if (!settings.Commands || _locked || _view.Open && _view.Page == Page.Welcome) return;
        if (_ears != null) { Close(); EndTalk(); return; }
        _talking = true;
        int run = ++_talkRun;
        _view.Hidden = false; // asked for, so it also shows over what fills the screen
        _view.Talk = new(Talking.Listening) { Waking = true };
        _view.TalkLevel = 0;
        Open(Page.Talk, 60);
        _dirty = true;
        if (Microphones.Muted == true) { Answer("Your microphone is muted", button: "Unmute", opens: "unmute:", failed: true); return; }
        FindApps();
        var ears = _ears = new Ears();
        ears.Level = level => Later(() => { if (run != _talkRun) return; _view.TalkLevel = level; _dirty = true; });
        ears.Ready = () => Later(() => { if (run != _talkRun) return; _view.Talk = _view.Talk with { Waking = false }; _dirty = true; });
        ears.Words = words => Later(() => { if (run != _talkRun) return; _view.Talk = _view.Talk with { Heard = words }; _dirty = true; });
        ears.Done = said => Later(() => { if (run == _talkRun) Heard(said); });
        ears.Listen(settings.People, [.. _apps.Where(a => a.Kind == "app").Select(a => a.Name)]);
    }

    void EndTalk()
    {
        _talking = false;
        _talkRun++;
        _ears?.Stop();
        _ears = null;
        _view.TalkLevel = 0;
        _dirty = true;
    }

    /// <summary>What came out of the microphone.</summary>
    void Heard(Said said)
    {
        _ears = null;
        _view.TalkLevel = 0;
        _view.Talk = _view.Talk with { Heard = said.Text };
        switch (said.Trouble)
        {
            case Deaf.NoRecognizer: Answer("No English speech recognition on this PC", ["Add it in Windows' settings:", "Time & language, then Speech"], "Open settings", "ms-settings:speech", true); return;
            case Deaf.NoMicrophone: Answer("No microphone it can use", ["Plug one in, or allow desktop apps", "to use it in Windows' privacy settings"], "Open settings", "ms-settings:privacy-microphone", true); return;
            case Deaf.Failed: Answer("Windows' speech recognition stopped", ["Try once more"], failed: true); return;
        }
        if (said.Text == "") { Answer("Didn't hear anything", ["Try “pause” or “what's on my calendar”"], failed: true); return; }
        var command = Phrases.Match(said.Text, settings.People);
        if (command == null || said.Sure < Phrases.Needed(command.Verb))
        {
            Answer(command == null ? "Not a command I know" : "Not sure I heard that right", command == null ? ["Say “what can I say” for the list"] : ["Say it once more, a little slower"], failed: true);
            return;
        }
        if (command.Verb == Verb.Cancel) { Close(); EndTalk(); return; }
        Do_(command);
    }

    /// <summary>Says in the notch what was done, or why it couldn't be. It stays long enough to read.</summary>
    void Answer(string title, IReadOnlyList<string>? lines = null, string button = "", string opens = "", bool failed = false)
    {
        lines ??= [];
        _view.Talk = new(failed ? Talking.Failed : Talking.Done, _view.Talk.Heard, title, button, opens) { Lines = lines };
        _holdUntil = Now + (button != "" ? 8 : 3.5 + lines.Count * 0.8);
        _outSince = -1;
        _dirty = true;
    }

    void Failed(string title, string button = "", string opens = "", params string[] lines) => Answer(title, lines, button, opens, true);

    void TalkAct(int which)
    {
        if (which == NotchView.TalkToggle)
        {
            // "Cancel" while listening, "Say another" afterwards, and the microphone at the top does the same.
            if (_ears != null) { Close(); EndTalk(); }
            else Talk();
            return;
        }
        var opens = _view.Talk.Opens;
        if (opens == "unmute:") { if (Microphones.Mute(false)) { _view.MicMuted = false; Talk(); } return; }
        Close();
        EndTalk();
        if (opens.StartsWith("window:")) ShowSettings(page: opens[7..]);
        else if (opens.StartsWith("page:") && Enum.TryParse<Page>(opens[5..], out var page)) Open(page, 6);
        else if (opens != "") Start(opens);
    }

    // ---- doing it ----

    static string Clock(DateTime at) => Times.Full(at);
    static string Short(string text) { var one = string.Join(' ', text.Split((char[])null!, StringSplitOptions.RemoveEmptyEntries)); return one.Length > 60 ? one[..59] + "…" : one; }
    static string Length(int seconds) => string.Join(' ', new[] { (seconds / 3600, "hour"), (seconds % 3600 / 60, "minute"), (seconds % 60, "second") }.Where(p => p.Item1 > 0).Select(p => $"{p.Item1} {p.Item2}{(p.Item1 > 1 ? "s" : "")}"));

    /// <summary>Puts the notch away, and then does what would be in the way of it.</summary>
    void Away(Action then) { Close(); EndTalk(); then(); }

    void Do_(Command c)
    {
        var verb = c.Verb;
        switch (verb)
        {
            case Verb.Play or Verb.Pause or Verb.Next or Verb.Previous or Verb.WhatPlays or Verb.ShuffleOn or Verb.ShuffleOff: Sounding(c); break;

            case Verb.VolumeUp or Verb.VolumeDown or Verb.VolumeSet or Verb.Mute or Verb.Unmute:
            {
                if (_sound.Now is not { } now) { Failed("No speaker found"); break; }
                if (verb == Verb.Mute) { _sound.Mute(true); _view.Volume = (now.Item1, true); Answer("Muted"); break; }
                double level = verb == Verb.VolumeSet ? c.Number / 100.0 : verb == Verb.Unmute ? now.Item1 : Math.Clamp(now.Item1 + (verb == Verb.VolumeUp ? 0.1 : -0.1), 0, 1);
                SetVolume(level);
                Answer(verb == Verb.Unmute ? "Sound is on" : $"Volume {Math.Round(level * 100)}%");
                break;
            }
            case Verb.BrightnessUp or Verb.BrightnessDown or Verb.BrightnessSet: Lighting(c); break;

            case Verb.OpenNotch: Away(() => Open(Page.Home, 5)); break;
            case Verb.CloseNotch: Away(() => { }); break;
            case Verb.OpenSettings: Away(() => ShowSettings(page: c.Text)); break;
            case Verb.Help: Away(() => ShowSettings(page: "Voice commands")); break;
            case Verb.OpenPage: ShowPage(c.Text); break;

            case Verb.Today or Verb.Tomorrow or Verb.NextEvent or Verb.Join: Agenda_(c); break;
            case Verb.Weather or Verb.WeatherTomorrow or Verb.Rain: Sky_(verb); break;
            case Verb.CopyAgo: CopyAgain(c.Number); break;

            case Verb.TimerSet or Verb.TimerStart or Verb.TimerStop or Verb.TimerPause or Verb.TimerResume or Verb.TimerLeft: Timing(c); break;
            case Verb.WatchStart: if (!_view.Watch.Running) _view.Watch.Start(DateTime.UtcNow); Answer("Stopwatch is running", button: "Show", opens: "page:Timer"); _view.TimerMode = 1; break;
            case Verb.WatchStop:
                if (!_view.Watch.Running) { Failed("The stopwatch isn't running"); break; }
                _view.Watch.Pause(DateTime.UtcNow);
                Answer("Stopwatch stopped", button: "Show", opens: "page:Timer");
                _view.TimerMode = 1;
                break;
            case Verb.WatchReset: _view.Watch.Reset(); Answer("Stopwatch is at zero"); break;
            case Verb.Remind: RemindMe(c.Text); break;
            case Verb.Note:
                if (!settings.Note) { Failed("The note is switched off"); break; }
                _view.NoteText.Text = _view.NoteText.Text.Trim() == "" ? c.Text : _view.NoteText.Text.TrimEnd() + "\n" + c.Text;
                SaveNote();
                Answer("Added to your note", [Short(c.Text)], "Show", "page:Note");
                break;
            case Verb.Search:
                if (!_view.HasPage(Page.Find)) { Failed("Search is switched off"); break; }
                Away(() => { Open(Page.Find, 30); _view.Query.Text = c.Text; GetReady(); });
                break;

            case Verb.WifiOn or Verb.WifiOff or Verb.BluetoothOn or Verb.BluetoothOff or Verb.AirplaneOn or Verb.AirplaneOff: Radio_(verb); break;
            case Verb.Dark or Verb.Light:
            {
                bool dark = verb == Verb.Dark;
                if (IsDark() != dark) _view.Dark = SwitchDark();
                Answer(dark ? "Dark mode is on" : "Light mode is on");
                break;
            }
            case Verb.FocusOn or Verb.FocusOff:
                if (_view.Quiet != (verb == Verb.FocusOn)) SwitchFocus();
                Answer(verb == Verb.FocusOn ? "Focus is on" : "Focus is off", verb == Verb.FocusOn ? ["The notch's pop-ups wait.", "Windows' Do not disturb is separate."] : null);
                break;
            case Verb.AwakeOn or Verb.AwakeOff:
                _view.Awake = verb == Verb.AwakeOn;
                StayUp();
                Answer(_view.Awake ? "Staying awake" : "The PC may sleep again");
                break;
            case Verb.MicMute or Verb.MicUnmute:
            {
                bool muted = verb == Verb.MicMute;
                if (!Microphones.Mute(muted)) { Failed("No microphone found"); break; }
                _view.MicMuted = muted;
                Answer(muted ? "Microphone is off" : "Microphone is on");
                break;
            }
            case Verb.NightLight: Failed("Apps can't switch Night light", "Open it", "ms-settings:nightlight", "Windows has no way in for that"); break;

            case Verb.Screenshot: Away(() => Start("ms-screenclip:")); break;
            case Verb.Record: Away(() => { if (_view.Tape == Taping.No) Record(); }); break;
            case Verb.StopRecord:
                if (_view.Tape is not (Taping.On or Taping.Starting)) { Failed("Nothing is being recorded"); break; }
                Away(StopRecording);
                break;
            case Verb.CopyText: Away(() => GrabText()); break;
            case Verb.PickColor: Away(() => PickColor(own: false)); break;
            case Verb.Lock: Away(() => LockWorkStation()); break;
            case Verb.Sleep: Away(() => Task.Run(() => SetSuspendState(false, false, false))); break;
            case Verb.OpenApp: OpenApp(c.Text); break;
            case Verb.WindowsSettings: Away(() => Start("ms-settings:")); break;
            case Verb.ShowDesktop: Away(() => Chord(0x5B, 'D')); break;
            case Verb.Time: Answer("It's " + Clock(DateTime.Now)); break;
            case Verb.Date: Answer(DateTime.Now.ToString("dddd, MMMM d", CultureInfo.GetCultureInfo("en-US"))); break;
            case Verb.Battery:
                var power = _view.Power;
                if (power.Percent is not { } percent) { Failed("This PC has no battery"); break; }
                Answer($"Battery {percent}%" + (power.PluggedIn ? percent >= 100 ? ", full" : ", charging" : ""));
                break;

            case Verb.Call or Verb.Message: Chat(c); break;
            case Verb.OpenDiscord: Away(() => { _view.DiscordFound = DiscordInstalled() || DiscordRuns(); OpenDiscord(); }); break;
            case Verb.DiscordMute or Verb.DiscordUnmute or Verb.Deafen or Verb.Undeafen: DiscordVoice(verb); break;
            case Verb.Leave:
                if (_discord is not { } discord || _view.Voice?.Room == null) { Failed(_view.Voice != null ? "You're not in a call" : "Leaving needs Discord connected", _view.Voice != null ? "" : "Set it up", _view.Voice != null ? "" : "page:Discord"); break; }
                Tell(discord.Leave());
                Answer("Left the call");
                break;
            case Verb.Refused: Failed("Not by voice", lines: ["Shut down, restart, sign out and emptying", "the bin are left to you"]); break;
        }
    }

    void Sounding(Command c)
    {
#if WINDOWS
        if (_view.Track is not { } t) { Failed("No music player is open", lines: ["Start a song first, then ask again"]); return; }
        var song = t.Artist == "" ? t.Title : t.Title + " by " + t.Artist;
        switch (c.Verb)
        {
            case Verb.Play: if (!t.Playing) _music.Toggle(); Answer("Playing", [Short(song)]); break;
            case Verb.Pause: if (t.Playing) _music.Toggle(); Answer("Paused", [Short(song)]); break;
            case Verb.Next: if (!t.CanNext) { Failed("This player can't skip"); break; } _music.Next(); Answer("Next song"); break;
            case Verb.Previous: if (!t.CanPrevious) { Failed("This player can't go back"); break; } _music.Previous(); Answer("Previous song"); break;
            case Verb.WhatPlays: Answer(t.Title, t.Artist == "" ? [] : [t.Artist, t.Playing ? "Playing now" : "Paused"]); break;
            default:
                bool mix = c.Verb == Verb.ShuffleOn;
                if (t.Shuffle is not { } mixed) { Failed("This player has no shuffle"); break; }
                if (mixed != mix) { _view.Track = t with { Shuffle = mix }; _music.Shuffle(mix); }
                Answer(mix ? "Shuffle is on" : "Shuffle is off");
                break;
        }
#else
        Failed("This build has no music controls");
#endif
    }

    /// <summary>The screen may not have been asked yet how bright it is.</summary>
    void Lighting(Command c)
    {
        int run = _talkRun;
        bool told = false;
        void Set(double? from)
        {
            if (told || run != _talkRun) return;
            told = true;
            if (from is not { } now) { Failed("This screen can't be set from here", lines: ["Use the buttons on the monitor"]); return; }
            double to = c.Verb == Verb.BrightnessSet ? c.Number / 100.0 : Math.Clamp(now + (c.Verb == Verb.BrightnessUp ? 0.1 : -0.1), 0, 1);
            SetBrightness(to);
            Answer($"Brightness {Math.Round(to * 100)}%");
        }
        var reader = new Brightness(level => Later(() => { _view.Brightness = level; Set(level); }));
        reader.Follow();
        _ = Task.Delay(4000).ContinueWith(_ => Later(() => Set(null)));
        _brightness ??= new(level => Later(() => { if (_down.What != Do.Brightness) _view.Brightness = level; }));
    }

    void ShowPage(string name)
    {
        Page? page = name switch
        {
            "home" => Page.Home, "music" => Page.Music, "calendar" => Page.Calendar, "weather" => Page.Weather, "timer" => Page.Timer, "controls" => Page.Quick,
            "files" => Page.Shelf, "copy" => Page.Copy, "note" => Page.Note, "search" => Page.Find, "tools" => Page.Tools, "mirror" => Page.Mirror,
            "calculator" => Page.Calc, "mixer" => Page.Mixer, "speed test" => Page.Speed, "voice notes" => Page.Voice, "snippets" => Page.Snippets, "discord" => Page.Discord, _ => null
        };
        if (page is not { } p || !_view.HasPage(p)) { Failed("That page is switched off", "Settings", "window:"); return; }
        Away(() =>
        {
            Open(p, 8);
            if (p == Page.Mirror) Act(new(Do.Mirror), 0);
            else if (p == Page.Find) GetReady();
            else if (p == Page.Mixer) ReadApps();
            else if (p == Page.Discord) FindFaces();
            _loadAt = _pollAt = 0;
        });
    }

    void Agenda_(Command c)
    {
        if (!settings.Calendar) { Failed("The calendar is switched off", "Settings", "window:"); return; }
        if (settings.Agenda == "") { Failed("No calendar is connected yet", "Connect", "page:Calendar"); return; }
        var now = DateTime.Now;
        if (c.Verb == Verb.Join)
        {
            if (_view.Next is not { Link: not "" } m) { Failed("No meeting with a link is coming up"); return; }
            Away(() => Start(m.Link));
            return;
        }
        if (c.Verb == Verb.NextEvent)
        {
            var next = _view.Meetings.FirstOrDefault(m => m.Start > now.ToUniversalTime());
            if (next == null) { Answer("Nothing coming up this week"); return; }
            var at = next.Start.ToLocalTime();
            Answer(Short(next.Title), [(at.Date == now.Date ? "Today" : at.Date == now.Date.AddDays(1) ? "Tomorrow" : at.ToString("dddd", CultureInfo.GetCultureInfo("en-US"))) + " at " + Clock(at)]);
            return;
        }
        var day = c.Verb == Verb.Tomorrow ? now.Date.AddDays(1) : now.Date;
        var word = c.Verb == Verb.Tomorrow ? "tomorrow" : "today";
        var all = _view.Meetings.Where(m => m.Start.ToLocalTime() < day.AddDays(1) && m.End.ToLocalTime() > day && m.End > now.ToUniversalTime()).ToList();
        if (all.Count == 0) { Answer(c.Verb == Verb.Today ? "Nothing more today" : "Nothing tomorrow", _view.AgendaState == "" ? null : [_view.AgendaState]); return; }
        var lines = all.Take(all.Count > 5 ? 4 : 5).Select(m => (m.Start.ToLocalTime() < day ? "All day" : Clock(m.Start.ToLocalTime())) + "  " + Short(m.Title)).ToList();
        if (all.Count > 5) lines.Add($"and {all.Count - 4} more");
        Answer(all.Count == 1 ? $"One thing {word}" : $"{all.Count} things {word}", lines, "Calendar", "page:Calendar");
    }

    void Sky_(Verb verb)
    {
        if (settings.Town.Trim() == "" && !settings.Here) { Failed("Choose a town for the weather first", "Settings", "window:"); return; }
        if (_view.Weather is not { } w) { _weatherAt = 0; Failed("No weather yet", lines: ["It needs the internet. Ask again in a moment"]); return; }
        var place = w.Place == "" ? "" : w.Place.Split(',')[0];
        var days = w.Days;
        var today = DateOnly.FromDateTime(DateTime.Now);
        WeatherDay? Day(DateOnly d) => days.FirstOrDefault(x => x.Date == d);
        string Of(WeatherDay d) => $"High {d.High:0}°, low {d.Low:0}°" + (d.Wet is > 0 and var wet ? $", rain {wet}%" : "");
        if (verb == Verb.WeatherTomorrow)
        {
            if (Day(today.AddDays(1)) is not { } next) { Failed("No forecast for tomorrow yet"); return; }
            Answer("Tomorrow: " + new WeatherNow(next.High, next.Code, true, "").Words, [Of(next)], "Weather", "page:Weather");
        }
        else if (verb == Verb.Rain)
        {
            var wet = Day(today)?.Wet;
            if (w.Rain is { } rain) Answer("Rain is coming around " + Clock(rain.ToLocalTime()));
            else if (w.Words is "Rain" or "Drizzle" or "Thunder") Answer("It's raining now");
            else Answer(wet is >= 40 ? "Rain is likely today" : "No rain expected soon", wet is { } chance ? [$"{chance}% chance today"] : null);
        }
        else Answer($"{w.Degrees:0}°, {w.Words.ToLowerInvariant()}" + (place == "" ? "" : " in " + place), Day(today) is { } d ? [Of(d)] : null, "Weather", "page:Weather");
    }

    void CopyAgain(int ago)
    {
        // What was forgotten on the copy bar is forgotten here too.
        var all = _lately.All.Where(t => !settings.CopyBar || _view.Clips.Any(c => c.Picture == null && c.Text == t)).ToList();
        if (ago > all.Count) { Failed(all.Count == 0 ? "Nothing copied that I've seen yet" : all.Count == 1 ? "I only have 1 copied text" : $"I only have {all.Count} copied texts", lines: ["It's text only, since the notch started"]); return; }
        var text = all[ago - 1];
        if (!_copies.Put(text, _hwnd)) { Failed("The clipboard is busy. Try again"); return; }
        Answer("Copied, ready to paste", [Short(text)]);
    }

    void Timing(Command c)
    {
        var utc = DateTime.UtcNow;
        var timer = _view.Timer;
        if (!settings.Timer) { Failed("The timer is switched off", "Settings", "window:"); return; }
        if (c.Verb == Verb.TimerLeft)
        {
            Answer(timer.Active ? Length(Math.Max(1, (int)Math.Ceiling(timer.Left(utc).TotalSeconds))) + " left" + (timer.Paused ? ", paused" : "") : "No timer is running");
            return;
        }
        _view.TimerMode = 0;
        switch (c.Verb)
        {
            case Verb.TimerSet: timer.Reset(); timer.Length = TimeSpan.FromSeconds(c.Number); timer.Start(utc); Answer("Timer set for " + Length(c.Number), button: "Show", opens: "page:Timer"); break;
            case Verb.TimerStart: if (!timer.Running) timer.Start(utc); Answer("Timer is running", [Length((int)Math.Ceiling(timer.Left(utc).TotalSeconds)) + " left"], "Show", "page:Timer"); break;
            case Verb.TimerStop: if (!timer.Active) { Failed("No timer is running"); break; } timer.Reset(); _held = 0; Answer("Timer stopped"); break;
            case Verb.TimerPause: if (!timer.Running) { Failed("No timer is running"); break; } timer.Pause(utc); Answer("Timer paused"); break;
            case Verb.TimerResume: if (!timer.Paused) { Failed("No timer is paused"); break; } timer.Start(utc); Answer("Timer goes on"); break;
        }
    }

    void RemindMe(string said)
    {
        if (!settings.Timer) { Failed("Reminders are with the timer, which is off", "Settings", "window:"); return; }
        while (settings.Reminders.Count >= Reminder.Most && settings.Reminders.FindIndex(r => r.Said) is >= 0 and var told) settings.Reminders.RemoveAt(told);
        if (settings.Reminders.Count >= Reminder.Most) { Failed("There are too many reminders already"); return; }
        var now = DateTime.Now;
        var (text, at) = Reminder.Read(said, now);
        var when = at ?? Reminder.Chosen(_view.RemindIn, now);
        settings.Reminders = [.. settings.Reminders.Append(new(text, when.ToUniversalTime())).OrderBy(r => r.At)];
        settings.Save();
        Answer("Reminder set", [Short(text), (when.Date == now.Date ? "Today" : when.Date == now.Date.AddDays(1) ? "Tomorrow" : when.ToString("dddd", CultureInfo.GetCultureInfo("en-US"))) + " at " + Clock(when)]);
    }

    // ---- Wi-Fi, Bluetooth and airplane mode ----

    void Radio_(Verb verb)
    {
#if WINDOWS
        bool plane = verb is Verb.AirplaneOn or Verb.AirplaneOff, on = verb is Verb.WifiOn or Verb.BluetoothOn or Verb.AirplaneOff;
        bool wifi = plane || verb is Verb.WifiOn or Verb.WifiOff, blue = plane || verb is Verb.BluetoothOn or Verb.BluetoothOff;
        // Without its mouse or keyboard nobody could turn it on again.
        bool keep = blue && !on && _view.Gadgets.Any(d => d.Kind is "mouse" or "keyboard");
        if (keep && !plane) { Failed("Bluetooth stays on", "Open it", "ms-settings:bluetooth", "Your mouse or keyboard uses it"); return; }
        int run = _talkRun;
        _radioClicked = Now;
        _radiosAt = Now + 2.5;
        Task.Run(async () =>
        {
            bool did = true;
            try
            {
                if (wifi) did &= await Radios.Turn(false, on);
                if (blue && !keep) did &= await Radios.Turn(true, on);
            }
            catch (Exception) { did = false; }
            Later(() =>
            {
                _radiosAt = 0;
                if (did)
                {
                    if (wifi) (_view.Wifi, _view.Network) = (on, "");
                    if (blue && !keep) _view.BluetoothOn = on;
                }
                if (run != _talkRun) return;
                var page = plane ? "ms-settings:network-airplanemode" : blue ? "ms-settings:bluetooth" : "ms-settings:network-wifi";
                if (!did) Failed("Windows didn't let me switch that", "Open it", page);
                else if (!plane) Answer($"{(blue ? "Bluetooth" : "Wi-Fi")} is {(on ? "on" : "off")}");
                else Answer(keep ? "Wi-Fi is off" : $"Wi-Fi and Bluetooth are {(on ? "on" : "off")}",
                    keep ? ["Bluetooth stays on for your mouse or keyboard.", "Apps can't switch airplane mode itself."] : ["Apps can't switch airplane mode itself."]);
            });
        });
#else
        Failed("This build can't switch that", "Open it", "ms-settings:network");
#endif
    }

    // ---- apps and keys ----

    void OpenApp(string name)
    {
        int run = _talkRun;
        void In(List<Found> apps)
        {
            if (run != _talkRun) return;
            var best = Finder.Best(apps.Where(a => a.Kind == "app").ToList(), name, settings.Used, 1).FirstOrDefault();
            if (best == null || Finder.Fit(best.Name, name) < 50) { Failed($"No app called “{name}”"); return; }
            settings.Used[best.Open] = settings.Used.GetValueOrDefault(best.Open) + 1;
            settings.Save();
            Away(() => { _before = 0; Start(best.Open); });
        }
        if (_apps.Count > 0) In(_apps);
        else
        {
            _appsAt = Now;
            Finder.Downloads = DownloadsFolder();
            OnShellThread(() => { var all = Finder.Apps(); Later(() => { _apps = all; In(all); }); });
        }
    }

    static void Press(IEnumerable<Input> keys)
    {
        Input[] all = [.. keys];
        SendInput((uint)all.Length, all, Marshal.SizeOf<Input>());
    }
    static Input Down(int key) => new() { Type = 1, Key = (ushort)key };
    static Input Up(int key) => new() { Type = 1, Key = (ushort)key, Flags = 2 };
    static void Chord(int held, int key) => Press(held == 0 ? [Down(key), Up(key)] : [Down(held), Down(key), Up(key), Up(held)]);

    [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(nint hwnd, out uint process);

    // ---- Discord ----

    void DiscordVoice(Verb verb)
    {
        bool deaf = verb is Verb.Deafen or Verb.Undeafen, on = verb is Verb.DiscordMute or Verb.Deafen;
        if (!settings.Discord) { Failed("Discord is switched off", "Settings", "window:"); return; }
        if (!DiscordRuns()) { Failed("Discord isn't open", "Open it", "discord://"); return; }
        // Its shortcut only flips, so what Discord says about it counts, if it's connected.
        if (_view.Voice is { } now && (deaf ? now.Deaf : now.Muted) == on) { Answer(deaf ? on ? "Already deafened" : "You can already hear" : on ? "Already muted" : "Already unmuted"); return; }
        bool known = _view.Voice != null;
        SwitchVoice(deaf);
        var done = deaf ? on ? "Deafened in Discord" : "Undeafened in Discord" : on ? "Muted in Discord" : "Unmuted in Discord";
        Answer(known ? done : "Pressed Discord's " + (deaf ? "deafen" : "mute") + " shortcut", known ? null : ["It flips each time. Connect Discord and", "the notch knows which way it is"]);
    }

    /// <summary>
    /// Opens a person's chat with Discord's quick switcher. Keys are only sent while Discord is the window in front,
    /// and it looks again before every step. Apps can't press the call button, so that is left to the person.
    /// </summary>
    void Chat(Command c)
    {
        var name = c.Text;
        if (name == "") { Failed("Call who?", lines: ["Say “call” and then their name"]); return; }
        if (!DiscordInstalled() && !DiscordRuns()) { Failed("Discord isn't on this PC", "Get it", "https://discord.com/download"); return; }
        int run = _talkRun;
        bool call = c.Verb == Verb.Call;
        Answer("Opening Discord…", [name]);
        _holdUntil = Now + 30;
        Start("discord://");
        Task.Run(() =>
        {
            bool Mine() => run == Volatile.Read(ref _talkRun) && !_locked;
            // Waits for Discord to be in front, and for the keys of the shortcut to be let go of.
            bool Ready(double seconds)
            {
                var watch = Stopwatch.StartNew();
                while (watch.Elapsed.TotalSeconds < seconds && Mine())
                {
                    if (InFront() && !Holding()) return true;
                    Thread.Sleep(100);
                }
                return false;
            }
            bool sent = false;
            if (Ready(10))
            {
                Thread.Sleep(900); // it may only just have started
                if (Mine() && InFront() && !Holding())
                {
                    Chord(0x11, 'K');
                    Thread.Sleep(600);
                    // "@" keeps the list to people.
                    bool typed = true;
                    foreach (var letter in "@" + name)
                    {
                        if (!Mine() || !InFront() || Holding()) { typed = false; break; }
                        Press([new Input { Type = 1, Scan = letter, Flags = 4 }, new Input { Type = 1, Scan = letter, Flags = 4 | 2 }]);
                        Thread.Sleep(15);
                    }
                    if (typed)
                    {
                        Thread.Sleep(800);
                        if (Mine() && InFront() && !Holding()) { Chord(0, 0x0D); sent = true; }
                    }
                }
            }
            Later(() =>
            {
                if (run != _talkRun) return;
                if (sent) Answer(call ? $"Chat with {name} is open, press the call button" : $"Chat with {name} is open", ["Check that it's the right person"]);
                else Failed("Couldn't open the chat", lines: ["Discord wasn't in front the whole time,", "so nothing more was typed"]);
                _holdUntil = Now + 6;
            });
        });
    }

    static bool Holding()
    {
        foreach (var key in new[] { 0x10, 0x11, 0x12, 0x5B, 0x5C }) if ((GetAsyncKeyState(key) & 0x8000) != 0) return true;
        return false;
    }

    static bool InFront()
    {
        GetWindowThreadProcessId(GetForegroundWindow(), out uint id);
        if (id == 0) return false;
        try
        {
            using var p = Process.GetProcessById((int)id);
            return p.ProcessName is "Discord" or "DiscordPTB" or "DiscordCanary";
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }
}
