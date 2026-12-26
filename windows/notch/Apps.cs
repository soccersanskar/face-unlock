using System.Diagnostics;
using System.Runtime.InteropServices;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// The volume of each app, the same as in Windows' own mixer. An app can have several streams of sound, on several
/// speakers and from several processes. They are shown and changed as one.
/// </summary>
sealed class Apps(Action<List<AppVolume>> changed)
{
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int Item(int i, out Sound.IDevice device);
    }
    [ComImport, Guid("77AA99A0-1BD6-484F-8BC7-2C654C9A9B6F"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IManager
    {
        [PreserveSig] int GetAudioSessionControl(nint session, int flags, out nint control);
        [PreserveSig] int GetSimpleAudioVolume(nint session, int flags, out nint volume);
        [PreserveSig] int GetSessionEnumerator(out ISessions sessions);
    }
    [ComImport, Guid("E2F5BB11-0570-40CA-ACDD-3AA01277DEE8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface ISessions
    {
        [PreserveSig] int GetCount(out int n);
        [PreserveSig] int GetSession(int i, [MarshalAs(UnmanagedType.IUnknown)] out object session);
    }
    [ComImport, Guid("BFB7FF88-7239-4FC9-8FA2-07C950BE9C6D"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    internal interface IControl
    {
        [PreserveSig] int GetState(out int state);
        [PreserveSig] int GetDisplayName(out nint name);
        [PreserveSig] int SetDisplayName(nint name, nint context);
        [PreserveSig] int GetIconPath(out nint path);
        [PreserveSig] int SetIconPath(nint path, nint context);
        [PreserveSig] int GetGroupingParam(out Guid group);
        [PreserveSig] int SetGroupingParam(in Guid group, nint context);
        [PreserveSig] int RegisterAudioSessionNotification(nint events);
        [PreserveSig] int UnregisterAudioSessionNotification(nint events);
        [PreserveSig] int GetSessionIdentifier(out nint id);
        [PreserveSig] int GetSessionInstanceIdentifier(out nint id);
        [PreserveSig] int GetProcessId(out int id);
        [PreserveSig] int IsSystemSoundsSession();
    }
    [ComImport, Guid("87CE5498-68D6-44E5-9215-6DA47EF883D8"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IShare
    {
        [PreserveSig] int SetMasterVolume(float level, nint context);
        [PreserveSig] int GetMasterVolume(out float level);
        [PreserveSig] int SetMute(int mute, nint context);
        [PreserveSig] int GetMute(out int mute);
    }

    internal const int Playing = 1; const int Over = 2;

    readonly object _gate = new();
    readonly Dictionary<string, double> _levels = [];
    readonly Dictionary<string, bool> _mutes = [];
    bool _on, _running;

    // What the thread keeps for itself.
    readonly Dictionary<string, List<IShare>> _shares = [];
    readonly Dictionary<string, (string Name, SKImage? Icon)> _known = [];

    /// <summary>Reads it every second for as long as it's on.</summary>
    public void Follow(bool on)
    {
        lock (_gate)
        {
            _on = on;
            if (_running) { Monitor.Pulse(_gate); return; }
            if (!on) return;
            try
            {
                var t = new Thread(Work) { IsBackground = true, Name = "Apps" };
                t.TrySetApartmentState(ApartmentState.MTA);
                t.Start();
                _running = true;
            }
            catch (Exception) { }
        }
    }

    /// <summary>Can be called as often as a slider moves. Only the newest level is applied.</summary>
    public void Set(string id, double level) { lock (_gate) { _levels[id] = Math.Clamp(level, 0, 1); _mutes[id] = false; Monitor.Pulse(_gate); } }
    public void Mute(string id, bool on) { lock (_gate) { _mutes[id] = on; Monitor.Pulse(_gate); } }

    void Work()
    {
        long read = 0;
        while (true)
        {
            KeyValuePair<string, double>[] levels;
            KeyValuePair<string, bool>[] mutes;
            lock (_gate)
            {
                long left = read == 0 ? 0 : 1000 - (Environment.TickCount64 - read);
                if (_on && _levels.Count == 0 && _mutes.Count == 0 && left > 0) Monitor.Wait(_gate, (int)left);
                (levels, mutes) = ([.. _levels], [.. _mutes]);
                _levels.Clear();
                _mutes.Clear();
                if (!_on && levels.Length == 0 && mutes.Length == 0) 
                {
                    // Before anyone can start the next thread, which uses the same list.
                    try { Release(); } catch (Exception) { }
                    _running = false;
                    return;
                }
            }
            try
            {
                foreach (var (id, level) in levels) foreach (var s in _shares.GetValueOrDefault(id) ?? []) s.SetMasterVolume((float)level, 0);
                foreach (var (id, mute) in mutes) foreach (var s in _shares.GetValueOrDefault(id) ?? []) s.SetMute(mute ? 1 : 0, 0);
                if (read != 0 && Environment.TickCount64 - read < 1000) continue;
                var all = Read();
                // What was asked for in the meantime is newer than what has just been read.
                lock (_gate) if (_levels.Count > 0 || _mutes.Count > 0) { read = Environment.TickCount64; continue; }
                changed(all);
            }
            catch (Exception) { } // speakers that are pulled out halfway
            read = Environment.TickCount64;
        }
    }

    void Release()
    {
        foreach (var s in _shares.Values.SelectMany(l => l)) Marshal.ReleaseComObject(s);
        _shares.Clear();
    }

    /// <summary>Goes through what plays (0) or records (1), on every device. What it returns tells whether the session is kept.</summary>
    internal static void EachSession(int way, Func<object, bool> does)
    {
        var all = (Sound.IEnumerator)new Sound.Enumerator();
        if (all.EnumAudioEndpoints(way, 1, out nint made) != 0) return;
        var devices = (IDevices)Marshal.GetObjectForIUnknown(made);
        Marshal.Release(made);
        devices.GetCount(out int count);
        for (int i = 0; i < count; i++)
        {
            if (devices.Item(i, out var device) != 0) continue;
            if (device.Activate(typeof(IManager).GUID, 23, 0, out var o) == 0)
            {
                var manager = (IManager)o;
                if (manager.GetSessionEnumerator(out var sessions) == 0)
                {
                    sessions.GetCount(out int n);
                    for (int j = 0; j < n; j++) if (sessions.GetSession(j, out var session) == 0 && !does(session)) Marshal.ReleaseComObject(session);
                    Marshal.ReleaseComObject(sessions);
                }
                Marshal.ReleaseComObject(manager);
            }
            Marshal.ReleaseComObject(device);
        }
        Marshal.ReleaseComObject(devices);
        Marshal.ReleaseComObject(all);
    }

    List<AppVolume> Read()
    {
        Release();
        var found = new Dictionary<string, (string Name, SKImage? Icon, double Level, bool Muted, bool Playing)>();
        EachSession(0, Add);
        return [.. found.Select(f => new AppVolume(f.Key, f.Value.Name, f.Value.Level, f.Value.Muted, f.Value.Playing, f.Value.Icon))];

        bool Add(object session)
        {
            try
            {
                if (session is not IControl control || session is not IShare share) return false;
                if (control.GetState(out int state) != 0 || state == Over) return false;
                bool system = control.IsSystemSoundsSession() == 0;
                int process = 0;
                if (!system && (control.GetProcessId(out process) < 0 || process == 0 || process == Environment.ProcessId)) return false;
                if (share.GetMasterVolume(out float level) != 0 || share.GetMute(out int mute) != 0) return false;
                var (id, name, icon) = system ? ("", "System sounds", null) : Who(process);
                if (name == "") return false;
                // Several streams of one app count as the loudest of them.
                var was = found.GetValueOrDefault(id, (name, icon, 0, true, false));
                found[id] = (name, icon, Math.Max(was.Level, level), was.Muted && mute != 0, was.Playing || state == Playing);
                if (!_shares.TryGetValue(id, out var shares)) _shares[id] = shares = [];
                shares.Add(share);
                return true;
            }
            catch (Exception) { return false; } // one that can't be read doesn't stop the others
        }
    }

    // ---- which app a process belongs to ----

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    unsafe struct Entry { public int Size, Usage, Id; public nint Heap; public int Module, Threads, Parent, Priority, Flags; public fixed char File[260]; }
    [DllImport("kernel32.dll")] static extern nint OpenProcess(uint access, bool inherit, int id);
    [DllImport("kernel32.dll")] static extern bool CloseHandle(nint h);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern unsafe bool QueryFullProcessImageNameW(nint process, int flags, char* name, ref int size);
    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] static extern unsafe int GetApplicationUserModelId(nint process, ref int size, char* id);
    [DllImport("kernel32.dll")] static extern nint CreateToolhelp32Snapshot(uint what, int id);
    [DllImport("kernel32.dll")] static extern bool Process32FirstW(nint all, ref Entry e);
    [DllImport("kernel32.dll")] static extern bool Process32NextW(nint all, ref Entry e);

    internal static unsafe (string Path, string Package) Program(int id)
    {
        nint process = OpenProcess(0x1000, false, id); // enough to ask for its name, also when it runs as administrator
        if (process == 0) return ("", "");
        try
        {
            var name = stackalloc char[1024];
            int size = 1024;
            var path = QueryFullProcessImageNameW(process, 0, name, ref size) ? new string(name, 0, size) : "";
            size = 1024;
            return (path, GetApplicationUserModelId(process, ref size, name) == 0 ? new string(name) : "");
        }
        finally { CloseHandle(process); }
    }

    static unsafe int Parent(int id)
    {
        nint all = CreateToolhelp32Snapshot(2, 0);
        if (all == -1) return 0;
        try
        {
            var e = new Entry { Size = sizeof(Entry) };
            for (bool more = Process32FirstW(all, ref e); more; more = Process32NextW(all, ref e)) if (e.Id == id) return e.Parent;
            return 0;
        }
        finally { CloseHandle(all); }
    }

    (string Id, string Name, SKImage? Icon) Who(int process)
    {
        var (path, package) = Program(process);
        // Apps such as Teams and WhatsApp play their sound through Edge's parts, which they start themselves.
        for (int up = 0, id = process; up < 4 && Is(path, "msedgewebview2"); up++)
        {
            id = Parent(id);
            if (id == 0 || Program(id) is not { Path: not "" } above) break;
            (path, package) = above;
        }
        if (path == "")
        {
            // Belongs to Windows or to someone else, but its name is no secret.
            try { using var p = Process.GetProcessById(process); return ("?" + p.ProcessName, p.ProcessName, null); }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return ("", "", null); } // already gone
        }
        // Java and Python run the programs of others, so the window's title says more.
        if (Is(path, "javaw") || Is(path, "java") || Is(path, "pythonw") || Is(path, "python"))
        {
            var title = Title(process);
            if (!_known.TryGetValue(path, out var run)) _known[path] = run = ("", ShelfIcons.Load(path));
            return (path + "|" + process, title != "" ? title : Path.GetFileNameWithoutExtension(path), run.Icon);
        }
        var key = package != "" ? package : path;
        if (_known.TryGetValue(key, out var known)) return (key, known.Name, known.Icon);
        string name = "";
        SKImage? icon = null;
        if (package != "") (name, icon) = (ShelfIcons.NameOf(@"shell:AppsFolder\" + package), ShelfIcons.Load(@"shell:AppsFolder\" + package));
        if (name == "") try { name = FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() ?? ""; } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (name == "") name = Path.GetFileNameWithoutExtension(path);
        _known[key] = (name, icon ??= ShelfIcons.Load(path));
        return (key, name, icon);
    }

    static bool Is(string path, string program) => Path.GetFileNameWithoutExtension(path).Equals(program, StringComparison.OrdinalIgnoreCase);

    static string Title(int process)
    {
        try { using var p = Process.GetProcessById(process); return p.MainWindowTitle.Trim(); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return ""; }
    }
}
