using System.Diagnostics;
using System.Runtime.InteropServices;

namespace FaceUnlock.Notch;

sealed partial class Shell
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int MessageBoxW(nint hwnd, string text, string title, uint kind);

    bool _askingToGo;

    /// <summary>
    /// What the notch changed and that stays when it just closes: its wallpaper, the power mode of performance mode that it
    /// never got to end, and what old updates left. For the uninstaller, and the setup that takes only the notch away.
    /// </summary>
    internal static void PutAllBack()
    {
        try
        {
            var kept = Settings.Load();
            bool changed = false;
            if (Guid.TryParse(kept.BoostWas, out var was) && TrySetPowerMode(was)) { kept.BoostWas = ""; changed = true; }
            // Only while ours still hangs there: one they chose in Windows since then stays.
            if (kept.WallBefore != "" && Wall.Where(Path.Combine(Settings.Folder, "Wallpaper") + "\\").Count > 0 && Wall.Back(kept.WallBefore))
            {
                (kept.WallBefore, kept.Wall) = ("", "");
                changed = true;
            }
            if (changed) kept.Save();
            // The backup of Claude Code's settings from before the last change, which still has our lines in it.
            var backup = Claude.SettingsFile + ".before-notch";
            if (File.Exists(backup)) File.Delete(backup); // without Claude Code there isn't even the folder
            Updates.Tidy(all: true);
        }
        // Whatever goes wrong here, the rest of the uninstall goes on.
        catch (Exception e) { Crash.Note(e); }
    }

    /// <summary>
    /// Asks once, then starts the uninstaller without a window. It closes this program and face unlock, and takes away
    /// the program, what it kept and the setup file. Windows asks for permission first; saying no leaves everything.
    /// </summary>
    void UninstallAsked()
    {
        if (_askingToGo) return;
        _askingToGo = true;
        try
        {
            var remover = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "Uninstall.exe"));
            const uint OkCancel = 1, Warning = 0x30, SecondIsDefault = 0x100, OnTop = 0x40000;
            string what = Edition.Face ? "Your saved face, your password and your settings are deleted too." : "Your settings, pinned copies and note are deleted too.";
            if (!File.Exists(remover))
            {
                // A copy that was never installed, so there is nothing to run.
                Start("ms-settings:appsfeatures");
                return;
            }
            if (MessageBoxW(0, "FaceNotch closes and is removed from this PC, with its setup file.\n\n" + what, "Uninstall FaceNotch?", OkCancel | Warning | SecondIsDefault | OnTop) != 1) return;
            try { Process.Start(new ProcessStartInfo(remover, "/S") { UseShellExecute = true })?.Dispose(); }
            catch (System.ComponentModel.Win32Exception) { } // they said no to Windows
        }
        finally { _askingToGo = false; }
    }
}
