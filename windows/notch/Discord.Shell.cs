using System.Diagnostics;
using System.Net.Http;
using System.Runtime.InteropServices;
using System.Text.Json;
using Microsoft.Win32;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// The window's part in Discord: its shortcuts for everyone, and its voice call for who connected it.
sealed partial class Shell
{
    CancellationTokenSource? _following;
    Discord? _discord;
    double _discordAt, _discordNext, _discordCopyTill, _discordOpenTill;
    int _discordMissed, _discordPressed;
    bool _discordLooking;

    DiscordPass? DiscordKept
    {
        get
        {
            try { return Secret.Open(settings.DiscordKey) is { } kept ? JsonSerializer.Deserialize<DiscordPass>(kept) : null; }
            catch (JsonException) { return null; }
        }
        set { settings.DiscordKey = value == null ? "" : Secret.Close(JsonSerializer.Serialize(value)); settings.Save(); }
    }

    static bool DiscordRuns()
    {
        foreach (var name in new[] { "Discord", "DiscordPTB", "DiscordCanary" })
        {
            var all = Process.GetProcessesByName(name);
            foreach (var p in all) p.Dispose();
            if (all.Length > 0) return true;
        }
        return false;
    }

    /// <summary>Discord's installer, and the one from the Store, tell Windows that links to it open with it.</summary>
    static bool DiscordInstalled()
    {
        try { using var link = Registry.ClassesRoot.OpenSubKey(@"discord\shell\open\command"); return link?.GetValue(null) is string { Length: > 0 }; }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { return false; }
    }

    void OpenDiscord()
    {
        if (!_view.DiscordFound) { Close(); Start("https://discord.com/download"); return; }
        _discordOpenTill = Now + 30;
        _discordAt = 0;
        _view.DiscordOpening = true;
        Start("discord://");
    }

    /// <summary>Called twice a second. It looks every three seconds, and connects once if that was set up.</summary>
    void FollowDiscord()
    {
        _view.DiscordLinked = settings.DiscordKey != "";
        if (!settings.Discord) { HearDiscord(false); (_view.DiscordHere, _view.DiscordFound, _view.DiscordOpening) = (false, false, false); LeaveDiscordPage(); return; }
        if (_view.DiscordOpening && Now > _discordOpenTill) (_view.DiscordOpening, _dirty) = (false, true);
        if (Now < _discordAt || _discordLooking) return;
        _discordAt = Now + 3;
        _discordLooking = true;
        Task.Run(() =>
        {
            bool here = false, found = DiscordInstalled();
            try { here = DiscordRuns(); } catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { }
            Later(() =>
            {
                _discordLooking = false;
                if (here != _view.DiscordHere) (_view.DiscordHere, _discordNext, _discordMissed) = (here, 0, 0);
                _view.DiscordFound = found || here;
                if (here) _view.DiscordOpening = false;
                HearDiscord(here && settings.Discord && settings.DiscordKey != "");
            }, changed: here != _view.DiscordHere || (found || here) != _view.DiscordFound);
        });
    }

    void LeaveDiscordPage() { if (_view.Page == Page.Discord) { StopLinking(); _view.Go(Page.Quick); } }

    void HearDiscord(bool on)
    {
        if (!on)
        {
            if (_view.Linking == DiscordStep.Asking) return; // the first time there is nothing kept yet
            _following?.Cancel();
            (_following, _discord, _view.Voice) = (null, null, null);
        }
        else if (_following == null && Now >= _discordNext && DiscordKept is { } pass) Connect(pass.App, pass);
    }

    /// <param name="pass">Null the first time. Discord then asks the person.</param>
    void Connect(string app, DiscordPass? pass)
    {
        _following?.Cancel();
        var stop = _following = new();
        Discord? it = null;
        bool Mine() => _following == stop;
        it = new Discord(Discord.Pipe,
            now => Later(() => { if (Mine()) { _view.Voice = now; FindFaces(); } }, changed: _view.Open || _view.CallOut || now.Room != null != _view.InCall),
            // Never without a check: after disconnecting, an answer that was still on its way must not bring it back.
            kept => Later(() => { if (Mine()) { DiscordKept = kept; _view.DiscordLinked = true; } }));
        _discord = it;
        Task.Run(async () =>
        {
            DiscordException? why = null;
            bool found = true;
            try { found = await it.Follow(app, pass, () => Later(() => { if (Mine()) Linked(pass == null); }), stop.Token); }
            catch (OperationCanceledException) { }
            catch (DiscordException e) { why = e; }
            catch (Exception) { why = new("Lost the connection to Discord", false); }
            Later(() =>
            {
                if (!Mine()) return;
                (_following, _discord, _view.Voice) = (null, null, null);
                bool first = _view.Linking == DiscordStep.Asking;
                if (first)
                {
                    _view.Linking = DiscordStep.Steps;
                    _view.DiscordTrouble = !found ? "Start Discord first, then copy the ID again" : why?.Message ?? "Discord closed. Copy the ID again";
                    _discordCopyTill = Now + 900;
                    if (!_view.Open) _view.Say(_view.DiscordTrouble, true);
                }
                else if (why is { Final: true })
                {
                    // Trying the same again wouldn't help. The page says why, and offers to connect again.
                    DiscordKept = null;
                    (_view.DiscordLinked, _view.DiscordTrouble) = (false, why.Message);
                }
                else _discordNext = Now + Math.Min(120, 3 << Math.Min(5, _discordMissed++));
            });
        });
    }

    void Linked(bool first)
    {
        _discordMissed = 0;
        (_view.Linking, _view.DiscordTrouble) = (DiscordStep.None, "");
        if (first) { _view.DropAlert(); Did("Discord is connected"); }
    }

    // ---- connecting it the first time ----

    /// <summary>Something was copied while the notch waits for the app's number. Whether that was it.</summary>
    bool DiscordCopied()
    {
        if (_view.Linking != DiscordStep.Steps || Now > _discordCopyTill) return false;
        if (Discord.AppIn(Copies.Text(_hwnd)) is not { } app) return false;
        (_view.Linking, _view.DiscordTrouble) = (DiscordStep.Asking, "");
        Connect(app, null);
        if (!_view.Open) { _view.DropAlert(); Show(new("", "Now say yes in Discord", "It asks in its own window", "discord:", null, "headphones"), 14); }
        _dirty = true;
        return true;
    }

    void ActDiscord(int which)
    {
        switch (which)
        {
            case NotchView.VoicePage: _view.Go(Page.Discord); break;
            case NotchView.VoiceOpen: OpenDiscord(); break;
            case NotchView.VoiceMute: SwitchVoice(false); break;
            case NotchView.VoiceDeafen: SwitchVoice(true); break;
            case NotchView.VoiceLeave: if (_discord is { } d) Tell(d.Leave()); break;
            case NotchView.VoiceConnect: (_view.Linking, _view.DiscordTrouble, _discordCopyTill) = (DiscordStep.Steps, "", Now + 900); break;
            case NotchView.VoiceSite:
                _discordCopyTill = Now + 900;
                Close();
                Start(Discord.AppsPage);
                Show(new("", "Copy the Client ID when you're done", "Open the notch to see the steps", "discord:", null, "headphones"), 14);
                break;
            case NotchView.VoiceCancel: StopLinking(); break;
            case NotchView.VoiceForget: StopLinking(); DiscordKept = null; _view.DiscordLinked = false; Did("Discord disconnected"); break;
        }
        _dirty = true;
    }

    void StopLinking()
    {
        _following?.Cancel();
        (_following, _discord, _view.Voice, _view.Linking, _view.DiscordTrouble) = (null, null, null, DiscordStep.None, "");
    }

    /// <summary>What was asked of Discord may fail. The page simply keeps showing how it is.</summary>
    static void Tell(Task t) => t.ContinueWith(x => x.Exception, TaskScheduler.Default);

    // ---- mute and deafen ----

    /// <summary>
    /// Presses Discord's own shortcut. When it's connected, Discord tells whether that worked, and if not it's asked
    /// directly. That comes second because Discord takes it back when the notch closes, and then the microphone would be on again.
    /// </summary>
    void SwitchVoice(bool deaf)
    {
        var was = _view.Voice;
        int press = ++_discordPressed;
        PressDiscord(deaf ? (ushort)'D' : (ushort)'M');
        if (was == null || _discord is not { } d) return;
        bool want = deaf ? !was.Deaf : !was.Muted;
        Task.Delay(600).ContinueWith(_ => Later(() =>
        {
            if (press != _discordPressed || _discord != d || _view.Voice is not { } now || (deaf ? now.Deaf : now.Muted) == want) return;
            Tell(deaf ? d.Deafen(want) : d.Mute(want));
        }));
    }

    /// <summary>
    /// Ctrl+Shift and a letter. Discord hears it wherever it's typed, but so would the window in front, where it may mean something
    /// else. So the notch takes the keyboard for that moment and gives it back.
    /// </summary>
    void PressDiscord(ushort letter)
    {
        nint front = GetForegroundWindow();
        bool taken = front != _hwnd;
        if (taken)
        {
            SetWindowLongW(_hwnd, -20, GetWindowLongW(_hwnd, -20) & ~0x8000000);
            SetForegroundWindow(_hwnd);
            SetFocus(_hwnd);
        }
        void Back()
        {
            if (!taken) return;
            SetWindowLongW(_hwnd, -20, GetWindowLongW(_hwnd, -20) | 0x8000000);
            if (front != 0 && GetForegroundWindow() == _hwnd) SetForegroundWindow(front);
        }
        // Rather nothing than a shortcut in someone's document.
        if (GetForegroundWindow() != _hwnd) { Back(); if (_view.Voice == null) Trouble("Windows didn't allow that. Try again"); return; }
        var keys = new List<Input>();
        void Key(ushort k, bool up) => keys.Add(new Input { Type = 1, Key = k, Flags = up ? 2u : 0 });
        if ((GetAsyncKeyState(0x12) & 0x8000) != 0) Key(0x12, true);
        Key(0x11, false); Key(0x10, false); Key(letter, false);
        SendInput((uint)keys.Count, [.. keys], Marshal.SizeOf<Input>());
        // Held for a moment, because Discord looks at the keys instead of waiting for them.
        Task.Delay(70).ContinueWith(_ => Later(() =>
        {
            keys.Clear();
            Key(letter, true); Key(0x10, true); Key(0x11, true);
            SendInput((uint)keys.Count, [.. keys], Marshal.SizeOf<Input>());
            Task.Delay(30).ContinueWith(_ => Later(Back));
        }));
    }

    // ---- pictures of people ----

    static readonly HttpClient Pictures = new() { Timeout = TimeSpan.FromSeconds(15), MaxResponseContentBufferSize = 2_000_000 };
    readonly HashSet<string> _faceAsked = [];

    void FindFaces()
    {
        if (!_view.Open || _view.Page != Page.Discord) return; // only while someone looks
        if (_view.Faces.Count > 200) { _view.Faces.Clear(); _faceAsked.Clear(); }
        foreach (var p in _view.Voice?.Room?.People ?? [])
        {
            if (p.Picture == "" || !_faceAsked.Add(p.Picture)) continue;
            Task.Run(async () =>
            {
                try
                {
                    var data = await Pictures.GetByteArrayAsync(p.Picture);
                    if (SKImage.FromEncodedData(data) is { } face) Later(() => _view.Faces[p.Picture] = face);
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException) { Later(() => _faceAsked.Remove(p.Picture)); }
            });
        }
    }
}
