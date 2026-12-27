using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>Taking things off the desktop: the × on each of them, and "Reset desktop" for all at once.</summary>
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
        (Widgets, WidgetsLocked, Dock) = ([], false, false);
        (Desk, DeskStyle, DeskSize, DeskColour, DeskOwn) = (false, plain.DeskStyle, plain.DeskSize, plain.DeskColour, plain.DeskOwn);
        (DeskPlace, DeskX, DeskY, DeskWeather, DeskMusic, DeskMore) = (plain.DeskPlace, plain.DeskX, plain.DeskY, 0, 0, false);
        (DeskScreen, DeskAll) = (plain.DeskScreen, plain.DeskAll);
        TakeExtras(plain.DeskExtras);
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

    const float CrossRound = 11, CrossIn = 15;

    /// <summary>Where the × sits, in the upper right corner of what is this wide. All in dots of the screen.</summary>
    public static SKPoint CrossAt(float wide, float scale) => new(wide - CrossIn * scale, CrossIn * scale);

    public static bool OnCross(float x, float y, float wide, float scale)
    {
        var at = CrossAt(wide, scale);
        return (x - at.X) * (x - at.X) + (y - at.Y) * (y - at.Y) <= (CrossRound + 3) * (CrossRound + 3) * scale * scale;
    }

    /// <summary>A small round button that grows in as it comes.</summary>
    public static void DrawCross(SKCanvas g, SKPoint at, float scale, double seen)
    {
        float k = (float)Math.Clamp(seen, 0, 1);
        k = k * k * (3 - 2 * k);
        float round = CrossRound * scale * (0.6f + 0.4f * k), arm = round * 0.36f;
        using var back = new SKPaint { Color = new SKColor(28, 28, 32, (byte)(235 * k)), IsAntialias = true };
        using var rim = new SKPaint { Color = SKColors.White.WithAlpha((byte)(70 * k)), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = scale };
        using var line = new SKPaint { Color = SKColors.White.WithAlpha((byte)(255 * k)), IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeWidth = 1.8f * scale, StrokeCap = SKStrokeCap.Round };
        g.DrawCircle(at, round, back);
        g.DrawCircle(at, round, rim);
        g.DrawLine(at.X - arm, at.Y - arm, at.X + arm, at.Y + arm, line);
        g.DrawLine(at.X - arm, at.Y + arm, at.X + arm, at.Y - arm, line);
    }
}
