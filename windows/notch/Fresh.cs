using SkiaSharp;

namespace FaceUnlock.Notch;

/// <summary>What the notch says when there is a newer version: a pop-up, and after "Later" one quiet line on the home page.</summary>
public sealed partial class NotchView
{
    /// <summary>The newer version that can be installed, or nothing.</summary>
    public string Newer { get; set; } = "";
    const float NewerRoom = 32;
    double NewerLine => Newer != "" && Page == Page.Home ? NewerRoom : 0;

    /// <summary>"1.10.0" is said as 1.10.</summary>
    public static string Said(string version) => version.EndsWith(".0") && version.Count(c => c == '.') == 2 ? version[..^2] : version;

    public static Alert NewerAlert(string version) => new("", $"FaceNotch {Said(version)} is out", "Would you like it now?", "update:", null, "down", Button: "Update", Second: "Later");

    void NewerRow(SKCanvas g, double a)
    {
        if (Newer == "") return;
        float cy = (float)PageHeight - 27;
        Arrive(g, Page.Home, 5, p =>
        {
            double seen = a * p;
            Icon(g, "down", L + 9, cy, 14, White, seen * 0.6);
            Text.Draw(g, $"FaceNotch {Said(Newer)} is out", L + 23, cy + 4.3f, 12.5f, White, seen * 0.6);
            Pill(g, SKRect.Create(R - 70, cy - 12, 70, 24), "Update", seen, Do.Update);
        });
    }
}
