using System.ComponentModel;
using System.Diagnostics;
using Microsoft.Win32;
using SkiaSharp;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

/// <summary>
/// The dock's little arrow: the apps that have an icon by Windows' clock, in a panel of our own, so that Windows' taskbar
/// doesn't have to come out for them. Windows keeps their names and small pictures under NotifyIconSettings.
/// </summary>
sealed partial class Shell
{
    sealed record TrayApp(string Name, string Exe, nint Window, SKImage? Picture);

    static List<TrayApp> TrayApps()
    {
        var found = new Dictionary<string, TrayApp>(StringComparer.OrdinalIgnoreCase);
        // Asked once: asking by name looks through every process, for each of the dozens of names.
        var processes = Process.GetProcesses();
        try
        {
            var byName = processes.ToLookup(p => p.ProcessName, StringComparer.OrdinalIgnoreCase);
            using var all = Registry.CurrentUser.OpenSubKey(@"Control Panel\NotifyIconSettings");
            foreach (var id in all?.GetSubKeyNames() ?? [])
            {
                using var key = all!.OpenSubKey(id);
                if (key?.GetValue("ExecutablePath") is not string path) continue;
                var file = Path.GetFileNameWithoutExtension(path);
                // Windows' own have their place in the dock, and so do we.
                if (file == "" || file.StartsWith("FaceUnlock", StringComparison.OrdinalIgnoreCase) || file.Equals("explorer", StringComparison.OrdinalIgnoreCase) || found.ContainsKey(file)) continue;
                // Only those that run now have an icon there.
                var running = byName[file].ToArray();
                if (running.Length == 0) continue;
                string exe = "", name = "";
                nint window = 0;
                foreach (var p in running)
                    try
                        {
                            if (window == 0) window = p.MainWindowHandle;
                            if (exe == "") { exe = p.MainModule?.FileName ?? ""; name = p.MainModule?.FileVersionInfo.FileDescription?.Trim() ?? ""; }
                        }
                        catch (Exception e) when (e is Win32Exception or InvalidOperationException or IOException) { }
                if (exe == "" && File.Exists(path)) exe = path;
                if (name == "") name = (key.GetValue("InitialTooltip") as string)?.Split('\n')[0].Trim() is { Length: > 0 } tip ? tip : file;
                var picture = key.GetValue("IconSnapshot") is byte[] png && png.Length > 0 ? SKImage.FromEncodedData(png) : null;
                found[file] = new(name.Length > 40 ? name[..38] + "..." : name, exe, window, picture);
            }
        }
        catch (Exception e) when (e is System.Security.SecurityException or UnauthorizedAccessException or IOException) { Crash.Note(e); }
        finally { foreach (var p in processes) p.Dispose(); }
        return [.. found.Values.OrderBy(a => a.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    void TrayPanel(DockPane d)
    {
        var apps = TrayApps();
        nint menu = CreatePopupMenu();
        for (int i = 0; i < Math.Min(30, apps.Count); i++)
        {
            AppendMenuW(menu, 0, 100 + i, apps[i].Name.Replace("&", "&&"));
            if (apps[i].Picture is { } picture) _menuPictures[100 + i] = picture;
        }
        if (apps.Count > 0) AppendMenuW(menu, 0x800, 0, null);
        AppendMenuW(menu, 0, 1, "Wi-Fi, sound and more");
        if (_barAway) AppendMenuW(menu, 0, 2, "Show Windows' taskbar");
        d.View.Shut();
        GetCursorPos(out var p);
        nint front = _frontApp;
        SetForegroundWindow(d.Hwnd);
        _menu = true;
        int chosen = TrackPopupMenu(menu, 0x100 | 0x2 | (DockSide == 0 ? 0x20u : 0), p.X, p.Y, 0, d.Hwnd, 0);
        _menu = false;
        DestroyMenu(menu);
        _menuPictures.Clear();
        d.View.Leave();
        d.Inside = false;
        if (GetForegroundWindow() == d.Hwnd && front != 0 && !Minimised(front)) SetForegroundWindow(front);
        if (chosen >= 100 && chosen - 100 < apps.Count)
        {
            var app = apps[chosen - 100];
            if (app.Window != 0) ToFront(app.Window); else if (app.Exe != "") Launch(app.Exe);
        }
        else if (chosen == 1) { if (settings.Quick) { Tuck(false); Open(Page.Quick, 4); } else Taskbar.Press(0x5B, 'A'); }
        else if (chosen == 2) ShowOwn();
        foreach (var a in apps) a.Picture?.Dispose();
    }
}
