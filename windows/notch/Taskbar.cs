using System.Collections.Concurrent;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// Windows' own taskbar, while the dock stands in for it. It's only hidden, by its own setting and by hiding its windows, and
/// never before a watcher (starter/bar.c) runs that brings it back should the notch end in any way. How it was is written down
/// first. Every case is in DOCK-SAFETY.md. Explorer can take its time to answer, so all of this has a thread of its own.
/// </summary>
sealed unsafe class Taskbar(Action<Action> later)
{
    const string Main = "Shell_TrayWnd", Other = "Shell_SecondaryTrayWnd", Watcher = "FaceNotchBar.exe";
    const int HidesItself = 1, OnTop = 2;

    [StructLayout(LayoutKind.Sequential)] struct AppBar { public int Size; public nint Hwnd; public uint Message, Edge; public Rc At; public nint L; }
    [DllImport("shell32.dll")] static extern nuint SHAppBarMessage(uint what, ref AppBar d);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string cls, string? name);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(nint hwnd);
    [DllImport("user32.dll")] static extern bool ShowWindowAsync(nint hwnd, int how);
    [DllImport("user32.dll", EntryPoint = "SendMessageTimeoutW")] static extern nint Ask(nint hwnd, uint msg, nint w, nint l, uint flags, uint ms, out nint result);
    [DllImport("user32.dll")] static extern int GetSystemMetrics(int what);

    static string FileName => Path.Combine(Settings.Folder, "taskbar.txt");
    static int Me => Environment.ProcessId;

    readonly BlockingCollection<Action> _work = [];
    Thread? _thread;
    /// <summary>Where the dock keeps room for itself, by window.</summary>
    readonly Dictionary<nint, (Rc Screen, int Side, int Thick)> _rooms = [];
    (int State, bool Shown)? _was;
    volatile bool _over;
    bool _wanted, _peeks;
    int _watchers;
    DateTime _peekFrom, _nearAt;

    /// <summary>Windows' taskbar is away, or came back because it can't be kept away.</summary>
    public Action<bool> Changed = _ => { };
    /// <summary>The place at the edge that a window of the dock got.</summary>
    public Action<nint, Rc> Placed = (_, _) => { };
    public Action PeekOver = () => { };

    void Do(Action a)
    {
        if (_over) return;
        if (_thread == null) { _thread = new Thread(Run) { IsBackground = true, Name = "taskbar" }; _thread.Start(); }
        _work.Add(a);
    }

    void Run()
    {
        while (!_over)
        {
            // Asleep while there is nothing to look after.
            // Nothing here may end the notch: an error would leave the taskbar to the watcher and the dock gone.
            try
            {
                if (_work.TryTake(out var a, _peeks ? 200 : _was != null ? 2000 : Timeout.Infinite)) a();
                else if (_peeks) Peeking(); else if (_wanted) Hold(); else Back();
            }
            catch (Exception e) { Crash.Note(e); Thread.Sleep(500); }
        }
    }

    // ---- away ----

    public void Hide(bool on) => Do(() => { _wanted = on; if (on) { _watchers = 0; Away(); } else Back(); });

    /// <summary>Something of the taskbar came up.</summary>
    public void Look() => Do(() => { if (_wanted && !_peeks) Hold(); });

    /// <summary>Explorer has started again: everything it knew of us is gone.</summary>
    public void Again() => Do(() =>
    {
        foreach (var hwnd in _rooms.Keys.ToArray()) { var (screen, side, thick) = _rooms[hwnd]; New(hwnd); Reserve(hwnd, screen, side, thick); }
        // The dock is away while the taskbar is out for a moment, and has to hear that this is over.
        if (_peeks) { _peeks = false; later(PeekOver); }
        if (_wanted) Away();
    });

    void Away()
    {
        // While Windows ends the session it has to stay as it is.
        if (GetSystemMetrics(0x2000) != 0 || !_wanted) return;
        if (!Watched() || !Answers(out nint bar)) { if (_was == null) { Recover(); Tell(false); } return; } // nor may one stay away from before
        if (_was == null)
        {
            // One left over from before knows better than the taskbar as it is now.
            _was = Read() is { } kept ? (kept.State, kept.Shown) : (State(bar), true);
            if (!Write()) { _was = null; Tell(false); return; }
        }
        Hold();
        Tell(true);
    }

    /// <summary>Keeps it away. Windows shows it again at times, as when the Start menu opens.</summary>
    void Hold()
    {
        if (_was == null) { if (_wanted) Away(); return; }
        if (!Alive()) { if (!Watched()) { _wanted = false; Back(); return; } }
        if (!File.Exists(FileName) && !Write() || !Answers(out nint bar)) return;
        int state = State(bar);
        if ((state & HidesItself) == 0) SetState(bar, state | HidesItself);
        foreach (nint w in Bars()) if (IsWindowVisible(w)) ShowWindowAsync(w, 0);
    }

    void Back()
    {
        _peeks = false;
        if (_was == null) { Recover(); Tell(false); return; } // it may have been away since before
        for (int i = 0; !Restore(_was); i++) { if (i == 5) return; Thread.Sleep(100); } // later again
        _was = null;
        End();
        Tell(false);
    }

    bool? _told;
    void Tell(bool away) { if (_told == away) return; _told = away; later(() => Changed(away)); }

    /// <summary>Everything as it was, before the notch ends. Waits a moment for it at most: the watcher does it otherwise.</summary>
    public void Leave(int ms = 1500)
    {
        if (_thread == null || _over) return;
        using var done = new ManualResetEventSlim();
        _work.Add(() =>
        {
            _over = true;
            foreach (nint hwnd in _rooms.Keys) Remove(hwnd);
            _rooms.Clear();
            if (_was == null) Recover(); else if (Restore(_was)) End();
            try { done.Set(); } catch (ObjectDisposedException) { }
        });
        done.Wait(ms);
    }

    /// <summary>From what is written down, by whoever finds it: when the notch breaks, or when it starts with the dock switched off.</summary>
    public static void Recover() { for (int i = 0; i < 5 && File.Exists(FileName) && !Restore(); i++) Thread.Sleep(150); }

    /// <param name="known">How it was, should the file be gone: it's put back all the same.</param>
    static bool Restore((int State, bool Shown)? known = null)
    {
        if ((Read() ?? known) is not { } was) return true;
        if (!Answers(out nint bar)) return false;
        if (State(bar) != was.State) SetState(bar, was.State);
        if (was.Shown) foreach (nint w in Bars()) if (!IsWindowVisible(w)) ShowWindowAsync(w, 8);
        Thread.Sleep(40);
        if (State(bar) != was.State || was.Shown && !IsWindowVisible(bar)) return false;
        try { if (File.Exists(FileName)) File.Delete(FileName); return true; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    // ---- Explorer ----

    /// <summary>Whether the taskbar is there and not stuck, as we would be stuck with it otherwise.</summary>
    static bool Answers(out nint bar) => (bar = FindWindowW(Main, null)) != 0 && Ask(bar, 0, 0, 0, 2, 400, out _) != 0;
    static List<nint> Bars()
    {
        var all = new List<nint>();
        foreach (var name in new[] { Main, Other }) for (nint w = 0; (w = FindWindowExW(0, w, name, null)) != 0;) all.Add(w);
        return all;
    }
    static int State(nint bar) { var d = new AppBar { Size = sizeof(AppBar), Hwnd = bar }; return (int)SHAppBarMessage(4, ref d) & 3; }
    static void SetState(nint bar, int state) { var d = new AppBar { Size = sizeof(AppBar), Hwnd = bar, L = state }; SHAppBarMessage(10, ref d); }

    // ---- what is written down: see starter/bar.c, which reads the same ----

    static (int State, bool Shown)? Read()
    {
        try
        {
            var words = File.ReadAllText(FileName).Split(' ', StringSplitOptions.RemoveEmptyEntries);
            return words is ["FNB1", var state, var shown, ..] && int.TryParse(state, out int s) ? (s & 3, shown.Trim() != "0") : (OnTop, true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }

    bool Write()
    {
        if (_was is not { } was) return true;
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            var line = string.Join(' ', ["FNB1", was.State.ToString(CultureInfo.InvariantCulture), was.Shown ? "1" : "0", .. _rooms.Keys.Select(h => ((long)h).ToString(CultureInfo.InvariantCulture))]);
            using (var f = new FileStream(FileName + ".new", FileMode.Create)) { f.Write(System.Text.Encoding.ASCII.GetBytes(line)); f.Flush(true); }
            File.Move(FileName + ".new", FileName, true);
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return false; }
    }

    // ---- the watcher ----

    static bool Alive() { if (!Mutex.TryOpenExisting($@"Local\FaceNotchBar-{Me}", out var m)) return false; m.Dispose(); return true; }

    /// <summary>Makes sure that someone watches. Without that the taskbar stays where it is.</summary>
    bool Watched()
    {
        // One that was just told to end isn't one to count on.
        for (int i = 0; _ending && Alive() && i < 40; i++) Thread.Sleep(50);
        _ending = false;
        if (Alive()) return true;
        var file = Path.Combine(AppContext.BaseDirectory, Watcher);
        // Something that ends it again and again won't stop.
        if (_watchers++ >= 3 || !File.Exists(file)) return false;
        try { using var p = Process.Start(new ProcessStartInfo(file, $"--watch {Me}") { UseShellExecute = false }); }
        catch (Exception e) when (e is Win32Exception or IOException) { return false; }
        for (int i = 0; i < 60; i++, Thread.Sleep(50))
        {
            if (!EventWaitHandle.TryOpenExisting($@"Local\FaceNotchBarReady-{Me}", out var ready)) continue;
            using (ready) return ready.WaitOne(4000) && Alive();
        }
        return false;
    }
    bool _ending;

    void End()
    {
        if (!EventWaitHandle.TryOpenExisting($@"Local\FaceNotchBarOver-{Me}", out var over)) return;
        using (over) over.Set();
        _ending = true;
    }

    // ---- Windows' own, for a moment ----

    static readonly HashSet<string> Its = [Main, Other, "NotifyIconOverflowWindow", "TopLevelWindowForOverflowXamlIsland", "XamlExplorerHostIslandWindow", "Windows.UI.Core.CoreWindow", "ControlCenterWindow", "Xaml_WindowedPopupClass", "#32768"];

    /// <summary>Brings the taskbar up, with its icons by the clock, until it isn't used any more.</summary>
    public void Peek() => Do(() =>
    {
        if (_was == null || !Answers(out nint bar)) { later(PeekOver); return; }
        (_peeks, _peekFrom, _nearAt) = (true, DateTime.UtcNow, DateTime.UtcNow.AddSeconds(1.5));
        _before = GetForegroundWindow();
        foreach (nint w in Bars()) ShowWindowAsync(w, 8);
        Thread.Sleep(60);
        // The Windows key and B goes to those icons, and so the taskbar comes out by itself.
        Press(0x5B, 'B');
    });

    void Peeking()
    {
        var now = DateTime.UtcNow;
        GetCursorPos(out var p);
        nint front = GetForegroundWindow();
        var name = Named(front);
        // The taskbar itself keeps the keyboard long after it was left. It only counts at the start, while it comes up.
        // Its menus and flyouts count for as long as they're in front.
        bool near = name is Main or Other ? (now - _peekFrom).TotalSeconds < 3 : Its.Contains(name);
        foreach (nint w in Bars()) near |= GetWindowRect(w, out var r) && p.X >= r.Left - 8 && p.X < r.Right + 8 && p.Y >= r.Top - 8 && p.Y < r.Bottom + 8;
        if (near) _nearAt = now;
        if ((now - _nearAt).TotalSeconds < 1 && (now - _peekFrom).TotalMinutes < 2) return;
        _peeks = false;
        // Or the hidden taskbar would keep the keyboard, and stay out.
        if (name is Main or Other && _before != 0) SetForegroundWindow(_before);
        Hold();
        later(PeekOver);
    }

    nint _before;

    static string Named(nint hwnd) { char* name = stackalloc char[128]; return hwnd == 0 ? "" : new string(name, 0, GetClassNameW(hwnd, name, 128)); }

    /// <summary>Presses keys together, as Windows opens most of its own things that way.</summary>
    public static void Press(params ushort[] keys)
    {
        var all = keys.Select(k => new Input { Type = 1, Key = k }).Concat(keys.Reverse().Select(k => new Input { Type = 1, Key = k, Flags = 2 })).ToArray();
        SendInput((uint)all.Length, all, sizeof(Input));
    }

    // ---- room for the dock ----

    public const uint RoomMessage = 0x8010;

    /// <summary>Asks Windows to keep an edge free, so that maximised windows end above the dock.</summary>
    public void Room(nint hwnd, Rc screen, int side, int thick) => Do(() =>
    {
        if (!_rooms.ContainsKey(hwnd)) New(hwnd);
        Reserve(hwnd, screen, side, thick);
        if (_was != null) Write();
    });

    public void NoRoom(nint hwnd) => Do(() => { if (!_rooms.Remove(hwnd)) return; Remove(hwnd); if (_was != null) Write(); });

    static void New(nint hwnd) { var d = new AppBar { Size = sizeof(AppBar), Hwnd = hwnd, Message = RoomMessage }; SHAppBarMessage(0, ref d); }
    static void Remove(nint hwnd) { var d = new AppBar { Size = sizeof(AppBar), Hwnd = hwnd }; SHAppBarMessage(1, ref d); }

    void Reserve(nint hwnd, Rc screen, int side, int thick)
    {
        var d = new AppBar { Size = sizeof(AppBar), Hwnd = hwnd, Edge = side switch { 1 => 0u, 2 => 2u, _ => 3u }, At = screen };
        void Thin() { if (side == 1) d.At.Right = d.At.Left + thick; else if (side == 2) d.At.Left = d.At.Right - thick; else d.At.Top = d.At.Bottom - thick; }
        Thin();
        SHAppBarMessage(2, ref d); // Windows moves it off the edges that others have
        Thin();
        SHAppBarMessage(3, ref d);
        _rooms[hwnd] = (screen, side, thick);
        var at = d.At;
        later(() => Placed(hwnd, at));
    }
}
