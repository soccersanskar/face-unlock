using System.Runtime.InteropServices;
using Microsoft.Win32;
using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>
/// Puts our pointers in place of Windows' own. Only for this sign-in and only in memory: nothing of Windows' settings is
/// written, so signing out always brings its own back.
/// </summary>
static class PointerSwap
{
    // Windows' numbers for its pointers, in the order of PointerKind.
    static readonly uint[] Ids = [32512, 32649, 32513, 32514, 32650, 32515, 32642, 32643, 32644, 32645, 32646, 32648, 32651];

    static string Folder => Path.Combine(Settings.Folder, "Pointers");
    /// <summary>There while ours are up, so that a start after an end without tidying knows to tidy.</summary>
    static string Marker => Path.Combine(Folder, "on");
    static bool _on;

    public static void Apply(Settings s)
    {
        try
        {
            if (!s.CursorChanged) { GiveBack(); return; }
            // Back to Windows' own first: whatever we don't replace this time, as with only a picture, stays its own.
            SystemParametersInfoW(0x57, 0, 0, 0);
            Directory.CreateDirectory(Folder);
            File.WriteAllText(Marker, "");
            _on = true;
            using var own = Picture(s);
            int side = Math.Clamp((int)Math.Round(Base() * Pointers.Sizes[Math.Clamp(s.CursorSize, 0, Pointers.Sizes.Length - 1)]), 20, 256);
            foreach (var kind in Enum.GetValues<PointerKind>())
            {
                bool mine = own != null && kind == PointerKind.Arrow;
                if (!mine && s.Cursor == 0) continue;
                var (file, moves) = Pointers.Make(s, kind, side, mine ? own : null);
                var path = Path.Combine(Folder, kind + (moves ? ".ani" : ".cur"));
                File.WriteAllBytes(path, file);
                Put(path, side, Ids[(int)kind]);
            }
            // A .cur or .ani of their own goes in as it is, at the size of the others.
            if (own == null && Own(s) is { } ready) Put(ready, side, Ids[0]);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { Crash.Note(e); }
    }

    static string? Own(Settings s)
    {
        if (s.CursorPicture == "") return null;
        var path = Path.Combine(Folder, Path.GetFileName(s.CursorPicture));
        return File.Exists(path) && (path.EndsWith(".cur", StringComparison.OrdinalIgnoreCase) || path.EndsWith(".ani", StringComparison.OrdinalIgnoreCase)) ? path : null;
    }

    static SKBitmap? Picture(Settings s)
    {
        if (s.CursorPicture == "" || !s.CursorPicture.EndsWith(".png", StringComparison.OrdinalIgnoreCase)) return null;
        var path = Path.Combine(Folder, Path.GetFileName(s.CursorPicture));
        return File.Exists(path) ? SKBitmap.Decode(path) : null;
    }

    /// <summary>Keeps a copy of a file they chose. Its name, or null if it isn't a picture that can be used.</summary>
    public static string? Keep(string chosen)
    {
        try
        {
            var kind = Path.GetExtension(chosen).ToLowerInvariant();
            if (kind is not (".png" or ".cur" or ".ani") || new FileInfo(chosen).Length > 4_000_000) return null;
            if (kind == ".png") { using var codec = SKCodec.Create(chosen); if (codec == null || codec.Info.Width > 2048 || codec.Info.Height > 2048) return null; }
            else if (LoadImageW(0, chosen, 2, 32, 32, 0x10) is var test && test == 0) return null;
            else DestroyCursor(test);
            Directory.CreateDirectory(Folder);
            File.Copy(chosen, Path.Combine(Folder, "own" + kind), true);
            return "own" + kind;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException) { return null; }
    }

    static void Put(string path, int side, uint id)
    {
        nint cursor = LoadImageW(0, path, 2, side, side, 0x10);
        // Windows owns it from here, unless it says no.
        if (cursor != 0 && !SetSystemCursor(cursor, id)) DestroyCursor(cursor);
    }

    /// <summary>The side of a pointer here: 32 at 100%, more with a larger scale or a larger pointer chosen in Windows.</summary>
    static int Base()
    {
        int scaled = GetSystemMetricsForDpi(13, GetDpiForSystem());
        using var key = Registry.CurrentUser.OpenSubKey(@"Control Panel\Cursors");
        return Math.Max(Math.Max(32, scaled), key?.GetValue("CursorBaseSize") is int chosen ? chosen : 32);
    }

    /// <summary>Windows' own again, if ours were up.</summary>
    public static void GiveBack()
    {
        try
        {
            if (!_on && !File.Exists(Marker)) return;
            SystemParametersInfoW(0x57, 0, 0, 0);
            _on = false;
            File.Delete(Marker);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern nint LoadImageW(nint instance, string name, uint type, int cx, int cy, uint flags);
    [DllImport("user32.dll")] static extern bool SetSystemCursor(nint cursor, uint id);
    [DllImport("user32.dll")] static extern bool DestroyCursor(nint cursor);
    [DllImport("user32.dll")] static extern bool SystemParametersInfoW(uint action, uint param, nint value, uint ini);
    [DllImport("user32.dll")] static extern uint GetDpiForSystem();
    [DllImport("user32.dll")] static extern int GetSystemMetricsForDpi(int index, uint dpi);
}
