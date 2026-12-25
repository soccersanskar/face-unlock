using System.Runtime.InteropServices;
using Microsoft.Win32;

namespace FaceUnlock.Notch;

/// <summary>
/// The sounds of the notch, and of notifications while it runs. Windows looks up what to play in a list of sounds that
/// each person can change, so ours goes in there instead of the ones that come with Windows, and theirs go back when
/// the notch closes. What someone chose themselves is left alone, also when that is no sound at all.
/// </summary>
static class Chime
{
    const string Events = @"AppEvents\Schemes\Apps\.Default\", Kept = @"Software\FaceUnlock\Sounds";
    static readonly string[] Names = ["Notification.Default", "Notification.IM", "Notification.Mail", "Notification.Reminder", "Notification.SMS", "SystemNotification", "MailBeep"];
    static readonly string Folder = Path.Combine(AppContext.BaseDirectory, "Sounds"), Soft = Path.Combine(Settings.Folder, "Sounds");
    /// <summary>In percent, for all sounds of the notch itself.</summary>
    static int _loud = 100;

    static bool Ours(string value) => value.StartsWith(Folder, StringComparison.OrdinalIgnoreCase) || value.Contains(@"\FaceUnlock\Notch\Sounds\", StringComparison.OrdinalIgnoreCase) || value.StartsWith(Soft, StringComparison.OrdinalIgnoreCase);
    static bool OfWindows(string value) => value.Contains(@"\media\", StringComparison.OrdinalIgnoreCase);

    /// <summary>Where this sound is, as loud as was chosen. A softer one is made once. Nothing if it's all the way down.</summary>
    static string FileOf(int tone, string tune, int least = 0)
    {
        int loud = Math.Max(_loud, least);
        if (loud <= 0) return "";
        var name = Settings.Tones[Math.Clamp(tone, 0, Settings.WindowsTone - 1)].ToLowerInvariant() + tune;
        string whole = Path.Combine(Folder, name + ".wav"), soft = Path.Combine(Soft, $"{name}-{loud}.wav");
        if (loud >= 100 || File.Exists(soft)) return loud >= 100 ? whole : soft;
        try
        {
            Directory.CreateDirectory(Soft);
            var made = Louder.At(File.ReadAllBytes(whole), loud);
            // The ones that were a different volume aren't needed any more.
            foreach (var old in Directory.GetFiles(Soft, name + "-??.wav").Concat(Directory.GetFiles(Soft, name + "-?.wav"))) try { File.Delete(old); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            File.WriteAllBytes(soft, made);
            return soft;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return whole; }
    }

    /// <summary>Has notifications sound like this from now on, this loud.</summary>
    public static void Take(int tone, int loud)
    {
        _loud = Math.Clamp(loud, 0, 100);
        if (tone == Settings.WindowsTone) { GiveBack(); return; }
        var wanted = tone == Settings.NoTone ? "" : FileOf(tone, "");
        if (wanted != "" && !File.Exists(wanted)) return;
        try
        {
            using var kept = Registry.CurrentUser.CreateSubKey(Kept);
            foreach (var name in Names)
            {
                using var now = Registry.CurrentUser.OpenSubKey(Events + name + @"\.Current", true);
                if (now == null) continue;
                var value = now.GetValue("", "", RegistryValueOptions.DoNotExpandEnvironmentNames) as string ?? "";
                bool held = kept.GetValue(name) != null && (value == "" || Ours(value));
                if (!held)
                {
                    if (!OfWindows(value)) { kept.DeleteValue(name, false); continue; }
                    kept.SetValue(name, value, now.GetValueKind(""));
                }
                now.SetValue("", wanted);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    /// <summary>Puts back what was there. Also after a crash, the next time it starts or when it's uninstalled.</summary>
    public static void GiveBack()
    {
        try
        {
            using (var kept = Registry.CurrentUser.OpenSubKey(Kept))
            {
                if (kept == null) return;
                foreach (var name in kept.GetValueNames())
                {
                    using var now = Registry.CurrentUser.OpenSubKey(Events + name + @"\.Current", true);
                    // Whoever changed it in the meantime keeps that.
                    if (now == null || now.GetValue("", "", RegistryValueOptions.DoNotExpandEnvironmentNames) is string { Length: > 0 } value && !Ours(value)) continue;
                    now.SetValue("", kept.GetValue(name, "", RegistryValueOptions.DoNotExpandEnvironmentNames)!, kept.GetValueKind(name));
                }
            }
            Registry.CurrentUser.DeleteSubKeyTree(Kept, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    [DllImport("winmm.dll", CharSet = CharSet.Unicode)] static extern bool PlaySoundW(string file, nint from, uint how);
    /// <summary>As one of Windows' own sounds, so it has their place in the volume mixer. It doesn't wait, and stays silent if it can't.</summary>
    static void Play(string file) { if (file != "") PlaySoundW(file, 0, 0x20000 | 0x1 | 0x2 | 0x200000); }

    /// <summary>Something came in. Windows plays it for its own pop-ups, so this is only for when it keeps those back.</summary>
    public static void Came(int tone)
    {
        if (tone < Settings.WindowsTone && Disturbing) Play(FileOf(tone, ""));
    }
    /// <summary>An agent is done, or failed.</summary>
    public static void Went(int tone, bool well)
    {
        if (tone == Settings.WindowsTone) Native.MessageBeep(well ? 0x40u : 0x10u);
        else if (tone != Settings.NoTone) Play(FileOf(tone, well ? "-good" : "-bad"));
    }
    /// <summary>A timer or a reminder is always heard, however soft the others are.</summary>
    public static void Up(int tone)
    {
        if (tone == Settings.WindowsTone) Native.MessageBeep(0x40); else Play(FileOf(tone == Settings.NoTone ? 0 : tone, "-good", 40));
    }
    /// <summary>To hear what is being chosen.</summary>
    public static void Try(int tone)
    {
        if (tone < Settings.WindowsTone) Play(FileOf(tone, "")); else if (tone == Settings.WindowsTone) PlaySoundW("Notification.Default", 0, 0x10000 | 0x1 | 0x200000);
    }

    [DllImport("ntdll.dll")] static extern int NtQueryWnfStateData(in ulong name, nint type, nint scope, out uint stamp, out uint value, ref uint size);
    /// <summary>"Do not disturb" is on. Windows has no official way to ask that on every version. If this one is gone, it counts as off.</summary>
    static bool Disturbing
    {
        get
        {
            try { uint size = 4; return NtQueryWnfStateData(0x0D83063EA3BF1C75, 0, 0, out _, out uint value, ref size) >= 0 && size == 4 && value != 0; }
            catch (EntryPointNotFoundException) { return false; }
        }
    }
}
