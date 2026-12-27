using System.Globalization;

namespace FaceUnlock.Notch;

/// <summary>
/// The Photo widget with a folder instead of one picture: which picture is next, and when. What it keeps is written as
/// "folder|seconds" where the one file would be, as a path never has a | in it.
/// </summary>
public sealed class Slideshow
{
    public static readonly (int Seconds, string Name)[] Every = [(10, "10 seconds"), (60, "Minute"), (600, "10 minutes"), (3600, "Hour")];
    public const int Usual = 60, Most = 5000;

    public static string Keep(string folder, int seconds = Usual) => folder + "|" + seconds.ToString(CultureInfo.InvariantCulture);

    /// <summary>Seconds is 0 for a single file, or nothing.</summary>
    public static (string Path, int Seconds) Read(string more)
    {
        int at = more.LastIndexOf('|');
        return at > 0 && int.TryParse(more.AsSpan(at + 1), NumberStyles.None, CultureInfo.InvariantCulture, out int s) && s > 0 ? (more[..at], s) : (more, 0);
    }

    /// <summary>The pictures right in it, by name. Empty if it can't be read.</summary>
    public static List<string> Pictures(string folder)
    {
        try
        {
            return [.. Directory.EnumerateFiles(folder).Where(f => Path.GetExtension(f).ToLowerInvariant() is ".jpg" or ".jpeg" or ".png" or ".bmp" or ".webp" or ".gif")
                .Take(Most).Order(StringComparer.OrdinalIgnoreCase)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or System.Security.SecurityException) { return []; }
    }

    double _left, _last = double.NaN;

    /// <summary>The picture that was shown last, so the next one follows it even when others came or went.</summary>
    public string At { get; private set; } = "";

    /// <summary>Whether it's time for another one. The time only runs while it can be seen.</summary>
    public bool Due(double now, bool seen, int seconds)
    {
        bool first = double.IsNaN(_last);
        if (seen && !first) _left -= now - _last;
        _last = now;
        if (!first && (!seen || _left > 0)) return false;
        _left = seconds;
        return true;
    }

    /// <summary>The one after the last, and from the beginning after the end.</summary>
    /// <param name="skip">How many more to pass over, for those that can't be read.</param>
    public string? Next(IReadOnlyList<string> all, int skip = 0)
    {
        if (all.Count == 0) return null;
        int i = 0;
        while (i < all.Count && StringComparer.OrdinalIgnoreCase.Compare(all[i], At) <= 0) i++;
        return all[(i + skip) % all.Count];
    }

    public void Showed(string file) => At = file;
}
