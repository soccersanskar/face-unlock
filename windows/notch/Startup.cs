using System.Diagnostics;
using Microsoft.Win32;

namespace FaceUnlock.Notch;

/// <summary>
/// What belongs to starting with Windows: the entry in Windows' list of startup apps, the picture for the starter, and how
/// long each start took.
/// </summary>
static class Startup
{
    /// <summary>The window of the starter, starter/start.c.</summary>
    public const string First = "FaceNotchFirst";
    public const string Starter = "FaceNotchStart.exe", Flag = "--startup";
    const string Run = @"Software\Microsoft\Windows\CurrentVersion\Run", Allowed = @"Software\Microsoft\Windows\CurrentVersion\Explorer\StartupApproved\Run", Name = "FaceNotch";
    static string PictureFile => Path.Combine(Settings.Folder, "first.bin");
    static string FilesFile => Path.Combine(Settings.Folder, "first.txt");
    static string LogFile => Path.Combine(Settings.Folder, "starts.txt");

    /// <summary>Switched off in Windows' own list of startup apps.</summary>
    public static bool Refused
    {
        get
        {
            try { using var k = Registry.CurrentUser.OpenSubKey(Allowed); return k?.GetValue(Name) is byte[] { Length: > 0 } b && (b[0] & 1) == 1; }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { return false; }
        }
    }

    /// <summary>
    /// Puts it in the list, or takes it out. The task at sign-in is what starts it, because Windows holds the apps of this list
    /// back. This entry finds it running and ends at once, or starts it should the task be missing.
    /// </summary>
    public static void List(bool on, bool allow = false)
    {
        try
        {
            using var run = Registry.CurrentUser.CreateSubKey(Run);
            var line = $"\"{Path.Combine(AppContext.BaseDirectory, "FaceUnlockNotch.exe")}\" {Flag}";
            if (!on) run.DeleteValue(Name, false); else if (run.GetValue(Name) as string != line) run.SetValue(Name, line);
            if (!on) try { File.Delete(PictureFile); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
            if (on && !allow) return;
            using var allowed = Registry.CurrentUser.OpenSubKey(Allowed, true);
            allowed?.DeleteValue(Name, false);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
    }

    /// <summary>The picture for the next start, and which files a start needs, so that the starter can read them ahead.</summary>
    public static void Keep(byte[] picture)
    {
        try
        {
            Directory.CreateDirectory(Settings.Folder);
            Put(PictureFile, picture);
            var here = AppContext.BaseDirectory;
            using var me = Process.GetCurrentProcess();
            var files = me.Modules.Cast<ProcessModule>().Select(m => m.FileName).Concat(AppDomain.CurrentDomain.GetAssemblies().Where(a => !a.IsDynamic).Select(a => a.Location))
                .Where(f => f.StartsWith(here, StringComparison.OrdinalIgnoreCase)).Select(f => Path.GetFileName(f)).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase);
            Put(FilesFile, System.Text.Encoding.Unicode.GetBytes(string.Join("\n", files) + "\n"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }

        static void Put(string file, byte[] what)
        {
            if (File.Exists(file) && File.ReadAllBytes(file).AsSpan().SequenceEqual(what)) return;
            File.WriteAllBytes(file + ".new", what);
            File.Move(file + ".new", file, true);
        }
    }

    // ---- how long it took ----

    static readonly List<(string What, double Seconds)> _times = [];
    /// <summary>Seconds since Windows made this process.</summary>
    public static void Mark(string what)
    {
        try { using var me = Process.GetCurrentProcess(); _times.Add((what, (DateTime.Now - me.StartTime).TotalSeconds)); } catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException) { }
    }

    /// <summary>One line for each of the last starts, only on this PC.</summary>
    public static void Note()
    {
        try
        {
            using var me = Process.GetCurrentProcess();
            var c = System.Globalization.CultureInfo.InvariantCulture;
            var line = me.StartTime.ToString("yyyy-MM-dd HH:mm:ss.f", c) + " " + string.Join(", ", _times.Select(t => $"{t.What} {t.Seconds.ToString("0.00", c)}"));
            var before = File.Exists(LogFile) ? File.ReadAllLines(LogFile) : [];
            File.WriteAllLines(LogFile, before.TakeLast(19).Append(line));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.ComponentModel.Win32Exception) { }
    }
}
