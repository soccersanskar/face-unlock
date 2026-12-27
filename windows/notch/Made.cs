namespace FaceUnlock.Notch;

/// <summary>A widget on the desktop.</summary>
/// <param name="Kind">clock, weather, music, battery, pc, calendar, photo, note, todo (the reminders), timer, week, worldclock, performance, sun, countdown, lyrics, record or bigdate.</param>
/// <param name="Size">0 small (160 x 176), 1 wide (336 x 160), 2 flat (336 x 128).</param>
/// <param name="X">Its upper left corner, in points from that of the screen's working area.</param>
/// <param name="Screen">The device name of its screen, or empty for the main one.</param>
/// <param name="Surface">One of Settings.Surface, or null for the same as everything.</param>
/// <param name="Zoom">How large it is, in percent of its shape.</param>
/// <param name="Colour">The color of its card as 0xRRGGBB, or -1 for none of its own.</param>
/// <param name="Ink">The color of what is written on it, or -1 for white.</param>
/// <param name="More">The file of its picture, for a photo. The towns, with | between them, for the world clock. "yyyy-MM-dd|name" for a countdown.</param>
public sealed record Widget(string Id, string Kind, int Size, double X, double Y, string Screen = "", int? Surface = null, string More = "", int Zoom = 100, int Colour = -1, int Ink = -1);

/// <summary>Everything that makes a look, under a name.</summary>
public sealed record Look_(string Name, int Surface, int Gradient, int GradientA, int GradientB, int Tint, bool Desk, int DeskStyle, int DeskColour, int DeskSize, int DeskPlace, List<Widget> Widgets, bool Dock, string Wall, bool WallMoves)
{
    /// <summary>The accent color and the color behind the black notch. -1 in looks that were saved before these were part of one.</summary>
    public int Accent { get; init; } = -1;
    public int Back { get; init; } = -1;
    /// <summary>The color of the glass. -1 leaves it as it is.</summary>
    public int GlassColor { get; init; } = -1;
    /// <summary>The fonts, corners, hover, design of the dock and the parts of the clock. -1 and null leave them as they are.</summary>
    public int Font { get; init; } = -1;
    public int ClockFont { get; init; } = -1;
    public int Corners { get; init; } = -1;
    public int Pointing { get; init; } = -1;
    public int DockStyle { get; init; } = -1;
    public ClockExtras? Clock { get; init; }
}
