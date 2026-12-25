using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FaceUnlock.Notch;

/// <summary>Which apps are using the microphone and the camera, from the list Windows keeps for its privacy settings.</summary>
static class Sensors
{
    const string Store = @"Software\Microsoft\Windows\CurrentVersion\CapabilityAccessManager\ConsentStore\";

    public static (string? Mic, string? Camera) Read() => (User("microphone"), User("webcam"));

    static string? User(string what)
    {
        try
        {
            using var all = Registry.CurrentUser.OpenSubKey(Store + what);
            if (all == null) return null;
            foreach (var name in all.GetSubKeyNames())
            {
                if (name == "NonPackaged")
                {
                    using var desktop = all.OpenSubKey(name);
                    foreach (var path in desktop?.GetSubKeyNames() ?? [])
                        // The key is the program's path. An entry stays open when a program crashes, so it has to be running too.
                        // The mirror is the notch's own.
                        if (InUse(desktop!, path) && path.Split('#')[^1] is var file && !file.Equals("FaceUnlockNotch.exe", StringComparison.OrdinalIgnoreCase) && Running(Path.GetFileNameWithoutExtension(file))) return Named(path.Replace('#', '\\'), file);
                }
                else if (InUse(all, name)) return name.Split('_')[0].Split('.')[^1];
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        return null;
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

    static string Named(string path, string file)
    {
        try { if (FileVersionInfo.GetVersionInfo(path).FileDescription is { Length: > 0 } words) return words; }
        catch (Exception e) when (e is IOException or ArgumentException) { }
        return Path.GetFileNameWithoutExtension(file);
    }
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
