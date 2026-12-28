using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Taking things off the desktop: one at a time, and "Reset desktop" for all at once.</summary>
public sealed partial class Settings
{
    /// <summary>
    /// The desktop as it was before anything was put on it: no widgets, no clock, nothing that moves, and the wallpaper's
    /// choices as they came. Saved looks and their own picture are kept. <see cref="WallBefore"/> stays until the old
    /// wallpaper really is back.
    /// </summary>
    public void ResetDesktop()
    {
        var plain = new Settings();
        Dock = false;
        // Locked widgets and a locked clock stay as they are.
        if (!WidgetsLocked)
        {
            Widgets = [];
            (Desk, DeskStyle, DeskSize, DeskColour, DeskOwn) = (false, plain.DeskStyle, plain.DeskSize, plain.DeskColour, plain.DeskOwn);
            (DeskPlace, DeskX, DeskY, DeskWeather, DeskMusic, DeskMore) = (plain.DeskPlace, plain.DeskX, plain.DeskY, 0, 0, false);
            (DeskScreen, DeskAll) = (plain.DeskScreen, plain.DeskAll);
            TakeExtras(plain.DeskExtras);
        }
        Match(false);
        FromWall(false);
        (Wall, WallMoves, WallFilm, WallMade) = ("", false, "", "");
        (WallDim, WallBlur, WallVivid, MoveStrength, MoveSpeed) = (0, 0, 100, 100, 100);
        LookBefore = null;
    }

    /// <summary>Whether what Windows shows is something we hung: a file of ours, or their own picture as picked here.</summary>
    public static bool HungByUs(IEnumerable<string> shown, string folder, string wall, string own) =>
        shown.Any(f => f.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase) || wall == "own" && own != "" && f.Equals(own, StringComparison.OrdinalIgnoreCase));
}

public sealed partial class NotchView
{
    /// <summary>After a reset nothing from before it can be taken back.</summary>
    public void ForgetUndos()
    {
        _undos.Clear();
        _past.Clear();
        _known = null;
    }

    /// <summary>Takes the clock off the desktop, with a way back for a moment.</summary>
    public void TakeDesk()
    {
        if (!Settings.Desk) return;
        Settings.Desk = false;
        CanUndo(Page.Desktop, () => Settings.Desk = true);
    }
}
