namespace FaceUnlock.Notch;

/// <summary>What a taskbar of ours looks like. Lengths are points at 100%.</summary>
/// <param name="Edge">How far it's away from the edge of the screen.</param>
/// <param name="Large">How large its icons are, with that much around them.</param>
/// <param name="Most">How much an icon grows below the pointer.</param>
/// <param name="Whole">It fills the whole edge of the screen.</param>
/// <param name="Split">Three bars beside each other: the start button, the apps, and the time.</param>
/// <param name="Status">It has the song, the signs and the time at its end.</param>
/// <param name="Bare">Only the icons, with nothing behind them.</param>
/// <param name="Fused">It has grown out of the edge of the screen, like the notch at the top: round only where it ends, and curved where it begins.</param>
/// <param name="Left">It's always a bar down the left side of the screen, with the apps from the top.</param>
/// <param name="Named">Every open app has its name beside its icon, and they start at the left.</param>
public sealed record DockShape(string Name, float Edge, float Large, float Under, float Near, float Pad, float Round, float Most, bool Whole = false, bool Split = false, bool Status = true, bool Bare = false, bool Named = false, bool Fused = false, bool Left = false)
{
    public static readonly DockShape[] All =
    [
        new("Notch", 0, 40, 8, 8, 16, 18, 0.3f, Fused: true),
        new("Dock", 18, 50, 12, 10, 14, 26, 0.44f),
        new("Bar", 0, 36, 7, 8, 14, 0, 0, Whole: true),
        new("Islands", 12, 40, 8, 8, 12, 20, 0.3f, Split: true),
        new("Classic", 0, 30, 9, 8, 14, 0, 0, Whole: true, Named: true),
        new("Small", 10, 32, 8, 7, 10, 24, 0.3f, Status: false),
        new("Only icons", 14, 54, 6, 14, 10, 0, 0.44f, Status: false, Bare: true),
        new("Side bar", 0, 36, 10, 8, 14, 0, 0, Whole: true, Left: true),
    ];
    public static readonly string[] Names = [.. All.Select(s => s.Name)];
    public static DockShape Of(int which) => All[Math.Clamp(which, 0, All.Length - 1)];
    /// <summary>The edge of the screen it goes to: 0 below, 1 left, 2 right.</summary>
    public int SideOf(int chosen) => Left ? 1 : Math.Clamp(chosen, 0, 2);

    /// <summary>With smaller icons it's lower, but there's always room for the two lines at its end.</summary>
    public float Tall(float icons) => Math.Max(!Status ? 40 : Whole ? 48 : 56, icons + 2 * Under);
    /// <summary>How much of the screen it keeps for itself.</summary>
    public float Keeps => Edge + Tall(Large) + (Whole ? 0 : 6);
    /// <summary>The start button, the apps and the time each have their own place.</summary>
    public bool Apart => Whole || Split;
}
