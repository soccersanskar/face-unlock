using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FaceUnlock.Notch;

/// <summary>
/// Which apps are using the microphone and the camera. Windows kept a list of that for its privacy settings, but newer versions of
/// Windows 11 no longer write it. So the recordings that run now and the cameras' own reports are asked as well.
/// </summary>
static class Sensors
{
    const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";

    /// <param name="Discord">Whether Discord is in a call.</param>
    public readonly record struct Use(string? Mic, string? Camera, bool Discord);

    public static Use Read()
    {
        var mic = Recordings.Now().Concat(User("microphone")).ToList();
        var camera = Cameras.Now().Concat(User("webcam"));
        // Discord is named last, because in a call the notch shows that anyway.
        return new(All(mic.OrderBy(IsDiscord)), All(camera), Calls(mic.Any(IsDiscord)));
    }

    /// <summary>Every app once, by its name, or null for none.</summary>
    static string? All(IEnumerable<string> paths) => string.Join(", ", paths.Select(Named).Distinct(StringComparer.OrdinalIgnoreCase)) is { Length: > 0 } names ? names : null;

    static bool _calls;
    static int _missed;

    /// <summary>
    /// A call begins when Discord records. It may let go of the microphone while it's muted, so the call goes on for as long as it still
    /// plays something. It's over after two looks without either, because changing the channel takes a moment.
    /// </summary>
    static bool Calls(bool records)
    {
        if (records || _calls && Recordings.Now(0).Any(IsDiscord)) _missed = 0;
        else if (!_calls || ++_missed >= 2) return _calls = false;
        return _calls = true;
    }

    static bool IsDiscord(string path) => Path.GetFileNameWithoutExtension(path) is "Discord" or "DiscordPTB" or "DiscordCanary";
    /// <summary>The mirror and the face unlock are our own.</summary>
    static bool Ours(string path) => Path.GetFileNameWithoutExtension(path) is var name && (name.Equals("FaceUnlockNotch", StringComparison.OrdinalIgnoreCase) || name.Equals("FaceUnlock", StringComparison.OrdinalIgnoreCase));

    /// <summary>The program of a process, unless it's ours or can't be found out.</summary>
    public static string? ProgramOf(int process)
    {
        if (process <= 0) return null;
        var path = Apps.Program(process).Path;
        if (path == "")
            try { using var p = Process.GetProcessById(process); path = p.ProcessName; }
            catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; }
        return Ours(path) ? null : path;
    }

    /// <summary>From the list for the privacy settings: programs by their path, and apps of the store by their name.</summary>
    static List<string> User(string what)
    {
        var found = new List<string>();
        try
        {
            using var all = Registry.CurrentUser.OpenSubKey(Store + what);
            foreach (var name in all?.GetSubKeyNames() ?? [])
            {
                if (name == "NonPackaged")
                {
                    using var desktop = all!.OpenSubKey(name);
                    foreach (var key in desktop?.GetSubKeyNames() ?? [])
                    {
                        // The key is the program's path. An entry stays open when a program crashes, so it has to be running too.
                        var path = key.Replace('#', '\\');
                        if (InUse(desktop!, key) && !Ours(path) && Running(Path.GetFileNameWithoutExtension(path))) found.Add(path);
                    }
                }
                else if (InUse(all!, name)) found.Add(name.Split('_')[0].Split('.')[^1]);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return found;
    }

    static bool InUse(RegistryKey parent, string name)
    {
        using var k = parent.OpenSubKey(name);
        return k?.GetValue("LastUsedTimeStart") is long start && start > 0 && k.GetValue("LastUsedTimeStop") is long stop && stop == 0;
    }

    static bool Running(string name)
    {
        var all = Process.GetProcessesByName(name);
        foreach (var p in all) p.Dispose();
        return all.Length > 0;
    }

    static readonly System.Collections.Concurrent.ConcurrentDictionary<string, string> Names = new();
    static string Named(string path) => Names.GetOrAdd(path, static path =>
    {
        try { if (path.Contains('\\') && FileVersionInfo.GetVersionInfo(path).FileDescription?.Trim() is { Length: > 0 } words) return words; }
        catch (Exception e) when (e is IOException or ArgumentException or UnauthorizedAccessException) { }
        return path.Contains('\\') ? Path.GetFileNameWithoutExtension(path) : path;
    });
}

/// <summary>All microphones at once, because each app picks its own.</summary>
static class Microphones
{
    [ComImport, Guid("0BD7A1BE-7A1A-44DB-8397-CC5392387B5E"), InterfaceType(ComInterfaceType.InterfaceIsIUnknown)]
    interface IDevices { [PreserveSig] int GetCount(out int n); [PreserveSig] int Item(int i, out Sound.IDevice device); }

    /// <summary>The ones that were muted from here. Others may have been muted on purpose before.</summary>
    static readonly HashSet<string> Ours = [];

    static bool Each(Func<string, Sound.IVolume, bool> does)
    {
        bool any = false;
        try
        {
            var all = (Sound.IEnumerator)new Sound.Enumerator();
            if (all.EnumAudioEndpoints(1, 1, out nint list) != 0 || list == 0) return false;
            var devices = (IDevices)Marshal.GetObjectForIUnknown(list);
            Marshal.Release(list);
            devices.GetCount(out int n);
            for (int i = 0; i < n; i++)
            {
                if (devices.Item(i, out var d) != 0) continue;
                d.GetId(out var id);
                if (d.Activate(typeof(Sound.IVolume).GUID, 23, 0, out var o) == 0) any |= does(id, (Sound.IVolume)o);
            }
        }
        catch (Exception e) when (e is COMException or InvalidCastException) { }
        return any;
    }

    /// <summary>Null when there is no microphone. Muted means that none of them hears anything.</summary>
    public static bool? Muted
    {
        get
        {
            bool open = false;
            bool any = Each((_, v) => { if (v.GetMute(out int m) != 0) return false; open |= m == 0; return true; });
            return any ? !open : null;
        }
    }

    public static bool Mute(bool on) => Each((id, v) =>
    {
        if (v.GetMute(out int now) != 0) return false;
        if (on) { if (now == 0) { Ours.Add(id); v.SetMute(1, 0); } return true; }
        // Back on: those that were muted from here, or all of them if none were.
        if (Ours.Count == 0 || Ours.Contains(id)) v.SetMute(0, 0);
        return true;
    }) && (on || Forget());
    static bool Forget() { Ours.Clear(); return true; }
}
