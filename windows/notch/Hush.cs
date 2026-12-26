using Microsoft.Win32;

namespace FaceUnlock.Notch;

/// <summary>
/// "Only in the notch": Windows' own pop-ups of other apps stay away, and what they say still arrives in Windows'
/// notification center. For each app Windows keeps whether its pop-ups may show, the same switch as in Windows' settings.
/// It is switched off for those apps while the notch shows them instead, and back on as soon as it doesn't, also when the notch
/// closes. What someone switched themselves is left alone. An app that never told anything before still pops up once.
/// </summary>
static class Hush
{
    const string Apps = @"Software\Microsoft\Windows\CurrentVersion\Notifications\Settings", Kept = @"Software\FaceUnlock\Banners", Value = "ShowBanner";
    static readonly object Turn = new();
    static bool _may = true;

    /// <summary>These have buttons that the notch hasn't, such as snooze, or are about the safety of the PC.</summary>
    static bool Stays(string app) => app.StartsWith("Microsoft.WindowsAlarms", StringComparison.OrdinalIgnoreCase) || app.StartsWith("Windows.Defender", StringComparison.OrdinalIgnoreCase)
        || app.Contains("SecHealthUI", StringComparison.OrdinalIgnoreCase) || app.StartsWith("Windows.SystemToast.Security", StringComparison.OrdinalIgnoreCase);

    /// <summary>Call it now and then, because apps come along.</summary>
    public static void Take()
    {
        lock (Turn)
        {
            if (!_may) return;
            try
            {
                using var kept = Registry.CurrentUser.CreateSubKey(Kept);
                using var apps = Registry.CurrentUser.OpenSubKey(Apps);
                if (apps == null) return;
                foreach (var name in apps.GetSubKeyNames())
                {
                    // Once is enough. If it's on again, someone wanted that.
                    if (Stays(name) || kept.GetValue(name) != null) continue;
                    using var app = apps.OpenSubKey(name, true);
                    var had = app?.GetValue(Value);
                    if (app == null || had is int and 0) continue;
                    // Written down first, so that it can be put back whatever happens.
                    kept.SetValue(name, had is int n ? n : -1, RegistryValueKind.DWord);
                    app.SetValue(Value, 0, RegistryValueKind.DWord);
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
    }

    /// <summary>Everything as it was.</summary>
    /// <param name="over">The notch is about to end, so nothing may be taken after this.</param>
    public static void GiveBack(bool over = false)
    {
        lock (Turn)
        {
            if (over) _may = false;
            try
            {
                using (var kept = Registry.CurrentUser.OpenSubKey(Kept))
                {
                    if (kept == null) return;
                    foreach (var name in kept.GetValueNames())
                    {
                        using var app = Registry.CurrentUser.OpenSubKey(Apps + "\\" + name, true);
                        if (app?.GetValue(Value) is not (int and 0)) continue;
                        if (kept.GetValue(name) is int had && had != -1) app.SetValue(Value, had, RegistryValueKind.DWord); else app.DeleteValue(Value, false);
                    }
                }
                Registry.CurrentUser.DeleteSubKeyTree(Kept, false);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or System.Security.SecurityException) { }
        }
    }
}
