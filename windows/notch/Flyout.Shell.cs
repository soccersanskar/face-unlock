using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using static FaceUnlock.Notch.Native;

namespace FaceUnlock.Notch;

// Windows' own volume and brightness pop-up sits over the dock, and the notch shows the same thing. While it does, Windows' one
// gets an empty outline: it's still there for Explorer, but nothing of it is painted or takes a click. FaceNotchBar.exe
// waits for the notch to end, however it ends, and gives the outline back.
sealed partial class Shell
{
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint FindWindowExW(nint parent, nint after, string? type, string? title);
    [DllImport("user32.dll")] static extern int SetWindowRgn(nint hwnd, nint region, bool redraw);
    [DllImport("gdi32.dll")] static extern nint CreateRectRgn(int left, int top, int right, int bottom);

    bool _flyoutHidden, _flyoutWatched;
    double _flyoutAt;

    void FollowFlyout()
    {
        bool hide = settings.VolumePopup && !_view.Hidden;
        if (!hide && !_flyoutHidden) return;
        // Without someone to give it back, it's left as it is.
        if (hide && !_flyoutWatched)
        {
            var file = Path.Combine(AppContext.BaseDirectory, "FaceNotchBar.exe");
            if (!File.Exists(file)) return;
            try { using var p = Process.Start(new ProcessStartInfo(file, $"--flyout {Environment.ProcessId}") { UseShellExecute = false }); }
            catch (Exception e) when (e is Win32Exception or IOException) { return; }
            _flyoutWatched = true;
        }
        foreach (var window in Flyouts()) SetWindowRgn(window, hide ? CreateRectRgn(0, 0, 0, 0) : 0, true);
        _flyoutHidden = hide;
    }

    /// <summary>Explorer's window for it. It only exists once it has been shown.</summary>
    static IEnumerable<nint> Flyouts()
    {
        // Windows 11: a topmost tool window without a name that never takes the focus, and isn't see-through.
        for (nint w = 0; (w = FindWindowExW(0, w, "XamlExplorerHostIslandWindow", "")) != 0;)
        {
            int kind = GetWindowLongW(w, -20);
            if ((kind & 0x08000088) == 0x08000088 && (kind & 0x80020) == 0 && IsExplorers(w)) yield return w;
        }
        // Windows 10.
        for (nint w = 0; (w = FindWindowExW(0, w, "NativeHWNDHost", "")) != 0;)
            if (FindWindowExW(w, 0, "DirectUIHWND", null) != 0 && IsExplorers(w)) yield return w;
    }

    static bool IsExplorers(nint window)
    {
        GetWindowThreadProcessId(window, out uint id);
        try { using var p = Process.GetProcessById((int)id); return p.ProcessName.Equals("explorer", StringComparison.OrdinalIgnoreCase); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return false; }
    }
}
